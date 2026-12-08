"use client";

import { useEffect, useMemo, useState, type FormEvent } from "react";
import { usePlatform } from "@/components/platform-provider";
import { apiFetch } from "@/lib/platform-api";
import { centsToBrlInput, maskBrlAmount, maskPixKey, validatePixKey } from "@/lib/input-masks";
import type {
  GameItemHistory,
  MarketListing,
  PixKeyType,
  WalletDeposit,
  WalletSummary,
  WalletWithdrawal,
} from "@/lib/platform-types";
import {
  depositStatusLabels,
  formatBrl,
  formatChangePercent,
  notifyWalletChanged,
  parseBrlToCents,
  priceReasonLabels,
  withdrawalStatusLabels,
} from "@/lib/wallet";

const inputClass =
  "w-full rounded-xl border border-slate-700 bg-[#0f1625] px-3 py-2.5 text-sm text-slate-100 outline-none focus:border-sky-400";
/** Money field filled from the cents, as in bank apps ("5000" shows 50,00), with a fixed R$ prefix. */
function BrlAmountInput({ value, onChange }: { value: string; onChange: (value: string) => void }) {
  return (
    <div className="relative">
      <span className="pointer-events-none absolute left-3 top-1/2 -translate-y-1/2 text-sm font-bold text-slate-400">R$</span>
      <input
        inputMode="numeric"
        placeholder="0,00"
        value={value}
        onChange={(event) => onChange(maskBrlAmount(event.target.value))}
        // Select the prefilled value on focus, so typing "25,00" replaces it instead of appending to it.
        onFocus={(event) => event.currentTarget.select()}
        className={`${inputClass} pl-10 text-right font-mono-num`}
        autoComplete="off"
      />
    </div>
  );
}

const primaryButton =
  "rounded-xl bg-orange-500 px-5 py-2 text-xs font-extrabold text-slate-950 hover:bg-orange-400 disabled:opacity-50";
const secondaryButton =
  "rounded-xl border border-slate-700 px-4 py-2 text-xs font-semibold text-slate-300";

function ModalHeader({ badge, title, onClose }: { badge: string; title: string; onClose: () => void }) {
  return (
    <div className="flex items-start justify-between">
      <div>
        <span className="rounded-full border border-emerald-600 bg-emerald-950/60 px-2.5 py-0.5 text-[10px] font-extrabold text-emerald-300">
          {badge}
        </span>
        <h3 className="mt-1 font-display text-xl font-extrabold">{title}</h3>
      </div>
      <button type="button" onClick={onClose} className="text-slate-400 hover:text-white" aria-label="Fechar">
        ✕
      </button>
    </div>
  );
}

function ErrorText({ message }: { message: string }) {
  return message ? (
    <p className="rounded-xl border border-rose-800 bg-rose-950/50 px-3 py-2 text-xs text-rose-300">{message}</p>
  ) : null;
}

function useWalletSummary() {
  const [summary, setSummary] = useState<WalletSummary | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    let active = true;
    apiFetch<WalletSummary>("/api/platform/wallet")
      .then((value) => active && setSummary(value))
      .catch((err) => active && setError(err instanceof Error ? err.message : "Não foi possível carregar a carteira."));
    return () => {
      active = false;
    };
  }, []);
  return { summary, error };
}

// ---------------------------------------------------------------- Top-up (Pix)

export function DepositModal() {
  const { closeModal, pushToast, refreshNotifications } = usePlatform();
  const { summary, error: summaryError } = useWalletSummary();
  const [amountText, setAmountText] = useState("50,00");
  const [deposit, setDeposit] = useState<WalletDeposit | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [errorMsg, setErrorMsg] = useState("");
  const [copied, setCopied] = useState(false);
  const [nowMs, setNowMs] = useState(() => Date.now());

  const pendingId = deposit?.status === "Pending" ? deposit.depositId : null;

  useEffect(() => {
    if (!pendingId) return;
    const timer = window.setInterval(() => setNowMs(Date.now()), 1000);
    return () => window.clearInterval(timer);
  }, [pendingId]);

  // Polls until the signed Woovi webhook confirms (or expires) the top-up on the server.
  useEffect(() => {
    if (!pendingId) return;
    let active = true;
    const timer = window.setInterval(async () => {
      try {
        const current = await apiFetch<WalletDeposit>(`/api/platform/wallet/deposits/${encodeURIComponent(pendingId)}`);
        if (!active || current.status === "Pending") return;
        setDeposit(current);
        if (current.status === "Completed") {
          notifyWalletChanged();
          void refreshNotifications();
          pushToast({ title: "Recarga confirmada!", body: `${formatBrl(current.amountCents)} adicionados à sua carteira.`, tone: "success" });
          closeModal();
        }
      } catch {
        // Temporary failure: keep polling; the credit happens server-side anyway.
      }
    }, 4000);
    return () => {
      active = false;
      window.clearInterval(timer);
    };
  }, [pendingId, closeModal, pushToast, refreshNotifications]);

  async function handleSubmit(event: FormEvent) {
    event.preventDefault();
    const cents = parseBrlToCents(amountText);
    if (cents === null || cents === 0 || !summary) {
      setErrorMsg("Informe o valor da recarga, por exemplo 50,00.");
      return;
    }
    if (cents < summary.limits.minDepositCents || cents > summary.limits.maxDepositCents) {
      setErrorMsg(`A recarga deve ficar entre ${formatBrl(summary.limits.minDepositCents)} e ${formatBrl(summary.limits.maxDepositCents)}.`);
      return;
    }
    setSubmitting(true);
    setErrorMsg("");
    try {
      const created = await apiFetch<WalletDeposit>("/api/platform/wallet/deposits", {
        method: "POST",
        body: JSON.stringify({ amountCents: cents }),
      });
      setNowMs(Date.now());
      setDeposit(created);
    } catch (err) {
      setErrorMsg(err instanceof Error ? err.message : "Não foi possível gerar o Pix.");
    } finally {
      setSubmitting(false);
    }
  }

  async function copyCode() {
    if (!deposit?.pix) return;
    try {
      await navigator.clipboard.writeText(deposit.pix.brCode);
      setCopied(true);
      window.setTimeout(() => setCopied(false), 2500);
    } catch {
      setErrorMsg("Não foi possível copiar automaticamente. Selecione o código e copie manualmente.");
    }
  }

  if (deposit) {
    const expiresAtMs = deposit.expiresAtUtc ? Date.parse(deposit.expiresAtUtc) : null;
    const remaining = expiresAtMs === null ? null : Math.max(0, Math.floor((expiresAtMs - nowMs) / 1000));
    return (
      <div className="space-y-4">
        <ModalHeader badge="RECARGA VIA PIX" title={`Pague ${formatBrl(deposit.amountCents)}`} onClose={closeModal} />
        {deposit.status === "Pending" && deposit.pix ? (
          <>
            {deposit.pix.qrCodeImageUrl && (
              <div className="flex justify-center">
                {/* Per-charge image hosted by Woovi; not routed through the Next.js image optimizer. */}
                {/* eslint-disable-next-line @next/next/no-img-element */}
                <img
                  src={deposit.pix.qrCodeImageUrl}
                  alt="QR Code Pix da recarga"
                  width={208}
                  height={208}
                  className="h-52 w-52 rounded-xl bg-white p-2"
                />
              </div>
            )}
            <label className="block space-y-1.5 text-[11px] text-slate-400">
              <span>Pix copia e cola</span>
              <textarea
                readOnly
                rows={3}
                value={deposit.pix.brCode}
                onFocus={(event) => event.currentTarget.select()}
                className="w-full resize-none rounded-xl border border-slate-700 bg-[#0f1625] p-2.5 font-mono text-[11px] text-slate-200"
              />
            </label>
            <button type="button" onClick={() => void copyCode()} className={`${primaryButton} w-full py-2.5`}>
              {copied ? "Código copiado ✓" : "Copiar código Pix"}
            </button>
            <div className="flex items-center justify-between text-[11px] text-slate-400">
              <span className="flex items-center gap-2">
                <span className="h-2 w-2 animate-pulse rounded-full bg-emerald-400" />
                Aguardando confirmação do banco…
              </span>
              {remaining !== null && (
                <span className="font-mono-num">
                  Expira em {Math.floor(remaining / 60)}:{String(remaining % 60).padStart(2, "0")}
                </span>
              )}
            </div>
            <p className="text-[11px] text-slate-500">
              Pode fechar esta janela: o saldo entra na carteira assim que o pagamento for confirmado.
            </p>
          </>
        ) : (
          <p className="rounded-xl border border-amber-700/50 bg-amber-950/30 p-3 text-[11px] text-amber-200">
            Recarga {depositStatusLabels[deposit.status].toLowerCase()}.
            {deposit.status === "Expired" && " Gere um novo Pix para adicionar saldo."}
          </p>
        )}
        <ErrorText message={errorMsg} />
        {deposit.status !== "Pending" && (
          <div className="flex justify-end">
            <button type="button" onClick={() => setDeposit(null)} className={primaryButton}>
              Gerar novo Pix
            </button>
          </div>
        )}
      </div>
    );
  }

  const quickValues = [2000, 5000, 10000];
  return (
    <form onSubmit={handleSubmit} className="space-y-4">
      <ModalHeader badge="RECARGA VIA PIX" title="Adicionar saldo" onClose={closeModal} />
      {summary && !summary.limits.pixAvailable ? (
        <p className="rounded-xl border border-amber-700/50 bg-amber-950/30 p-3 text-xs text-amber-200">
          Recargas via Pix estão indisponíveis no momento.
        </p>
      ) : (
        <>
          <label className="block space-y-1.5 text-xs text-slate-300">
            <span>Valor da recarga</span>
            <BrlAmountInput value={amountText} onChange={setAmountText} />
          </label>
          <div className="flex gap-2">
            {quickValues.map((cents) => (
              <button
                key={cents}
                type="button"
                onClick={() => setAmountText(centsToBrlInput(cents))}
                className="flex-1 rounded-xl border border-slate-700 bg-[#162033] py-2 text-xs font-bold text-slate-200 hover:border-sky-400"
              >
                {formatBrl(cents)}
              </button>
            ))}
          </div>
          {summary && (
            <p className="text-[11px] text-slate-400">
              Mínimo {formatBrl(summary.limits.minDepositCents)} · máximo {formatBrl(summary.limits.maxDepositCents)} por recarga.
            </p>
          )}
        </>
      )}
      <ErrorText message={errorMsg || summaryError} />
      <div className="flex justify-end gap-2.5">
        <button type="button" onClick={closeModal} className={secondaryButton}>
          Voltar
        </button>
        <button type="submit" disabled={submitting || !summary?.limits.pixAvailable} className={primaryButton}>
          {submitting ? "Gerando…" : "Gerar Pix"}
        </button>
      </div>
    </form>
  );
}

// ---------------------------------------------------------------- Withdrawal

const pixKeyTypes: {
  id: PixKeyType;
  label: string;
  placeholder: string;
  inputMode: "numeric" | "tel" | "email" | "text";
}[] = [
  { id: "CPF", label: "CPF", placeholder: "000.000.000-00", inputMode: "numeric" },
  { id: "EMAIL", label: "E-mail", placeholder: "voce@exemplo.com", inputMode: "email" },
  { id: "PHONE", label: "Celular", placeholder: "(11) 91234-5678", inputMode: "tel" },
  { id: "RANDOM", label: "Aleatória", placeholder: "xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx", inputMode: "text" },
  // Text keyboard: CNPJs issued since July 2026 can contain letters.
  { id: "CNPJ", label: "CNPJ", placeholder: "00.000.000/0000-00", inputMode: "text" },
];

export function WithdrawModal() {
  const { closeModal, openModal, pushToast } = usePlatform();
  const { summary, error: summaryError } = useWalletSummary();
  const [keyType, setKeyType] = useState<PixKeyType>("CPF");
  const [pixKey, setPixKey] = useState("");
  const [amountText, setAmountText] = useState("");
  const [twoFactorCode, setTwoFactorCode] = useState("");
  // null = still checking; only asked when the API requires 2FA for withdrawals.
  const [twoFactorEnabled, setTwoFactorEnabled] = useState<boolean | null>(null);
  const requiresTwoFactor = summary?.limits.withdrawalsRequireTwoFactor ?? false;

  useEffect(() => {
    if (!requiresTwoFactor) return;
    let active = true;
    void apiFetch<{ enabled: boolean }>("/api/platform/auth/2fa")
      .then((status) => {
        if (active) setTwoFactorEnabled(status.enabled);
      })
      .catch(() => {
        // Unknown: let the API decide (it answers with a clear message).
        if (active) setTwoFactorEnabled(true);
      });
    return () => {
      active = false;
    };
  }, [requiresTwoFactor]);
  const [submitting, setSubmitting] = useState(false);
  const [errorMsg, setErrorMsg] = useState("");

  async function handleSubmit(event: FormEvent) {
    event.preventDefault();
    if (!summary) return;
    const keyError = validatePixKey(keyType, pixKey);
    if (keyError) {
      setErrorMsg(keyError);
      return;
    }
    const cents = parseBrlToCents(amountText);
    if (cents === null || cents === 0) {
      setErrorMsg("Informe o valor do saque, por exemplo 50,00.");
      return;
    }
    if (cents > summary.balanceCents) {
      setErrorMsg(`Saldo insuficiente. Disponível: ${formatBrl(summary.balanceCents)}.`);
      return;
    }
    setSubmitting(true);
    setErrorMsg("");
    try {
      const withdrawal = await apiFetch<WalletWithdrawal>("/api/platform/wallet/withdrawals", {
        method: "POST",
        body: JSON.stringify({
          amountCents: cents,
          pixKey,
          pixKeyType: keyType,
          twoFactorCode: requiresTwoFactor ? twoFactorCode.replace(/\s/g, "") : undefined,
        }),
      });
      notifyWalletChanged();
      pushToast({
        title: "Saque solicitado",
        body:
          withdrawal.status === "PendingApproval"
            ? `${formatBrl(withdrawal.amountCents)} reservados. O Pix é enviado após a aprovação da equipe.`
            : `${formatBrl(withdrawal.amountCents)} · ${withdrawalStatusLabels[withdrawal.status]}.`,
        tone: "success",
      });
      closeModal();
    } catch (err) {
      setErrorMsg(err instanceof Error ? err.message : "Não foi possível solicitar o saque.");
      setTwoFactorCode("");
    } finally {
      setSubmitting(false);
    }
  }

  const selectedKeyType = pixKeyTypes.find((type) => type.id === keyType) ?? pixKeyTypes[0];
  const unavailable = summary !== null && !summary.limits.withdrawalsEnabled;
  const needsTwoFactorSetup = requiresTwoFactor && twoFactorEnabled === false;
  const checkingTwoFactor = requiresTwoFactor && twoFactorEnabled === null;
  return (
    <form onSubmit={handleSubmit} className="space-y-4">
      <ModalHeader badge="SAQUE VIA PIX" title="Sacar saldo" onClose={closeModal} />
      {summary && (
        <div className="flex justify-between rounded-xl border border-slate-800 bg-[#162033] p-3.5 text-xs">
          <span className="text-slate-300">Disponível para saque</span>
          <b className="font-mono-num text-sm text-emerald-400">{formatBrl(summary.balanceCents)}</b>
        </div>
      )}
      {unavailable ? (
        <p className="rounded-xl border border-amber-700/50 bg-amber-950/30 p-3 text-xs text-amber-200">
          Saques via Pix estão indisponíveis no momento.
        </p>
      ) : needsTwoFactorSetup ? (
        <div className="space-y-3 rounded-xl border border-sky-800/60 bg-sky-950/30 p-4 text-xs text-sky-100">
          <p>
            <b>Para sacar, ative a autenticação em 2 etapas (2FA).</b> Assim, mesmo com a sua senha, ninguém tira
            dinheiro da sua carteira sem o código do seu celular.
          </p>
          <button
            type="button"
            onClick={() => openModal({ kind: "two-factor" })}
            className="rounded-lg bg-sky-500 px-4 py-2 font-extrabold text-slate-950 hover:bg-sky-400"
          >
            Ativar 2FA agora
          </button>
        </div>
      ) : (
        <>
          <div className="grid grid-cols-5 gap-1.5 text-[11px] font-bold">
            {pixKeyTypes.map((type) => (
              <button
                key={type.id}
                type="button"
                onClick={() => {
                  if (type.id === keyType) return;
                  setKeyType(type.id);
                  // Each type has its own format: a CPF typed under "Celular" would only confuse.
                  setPixKey("");
                  setErrorMsg("");
                }}
                className={`rounded-lg border py-2 ${
                  keyType === type.id ? "border-sky-400 bg-sky-400/15 text-sky-300" : "border-slate-700 bg-[#162033] text-slate-300"
                }`}
              >
                {type.label}
              </button>
            ))}
          </div>
          <label className="block space-y-1.5 text-xs text-slate-300">
            <span>Chave Pix (precisa estar no seu nome)</span>
            <input
              value={pixKey}
              onChange={(event) => setPixKey(maskPixKey(keyType, event.target.value))}
              placeholder={selectedKeyType.placeholder}
              inputMode={selectedKeyType.inputMode}
              className={`${inputClass} ${keyType === "EMAIL" ? "" : "font-mono-num"}`}
              autoComplete="off"
              autoCapitalize="off"
              autoCorrect="off"
              spellCheck={false}
            />
          </label>
          <label className="block space-y-1.5 text-xs text-slate-300">
            <span>Valor</span>
            <BrlAmountInput value={amountText} onChange={setAmountText} />
          </label>
          {requiresTwoFactor && (
            <label className="block space-y-1.5 text-xs text-slate-300">
              <span>Código do aplicativo autenticador (2FA)</span>
              <input
                required
                inputMode="numeric"
                autoComplete="one-time-code"
                maxLength={7}
                placeholder="000000"
                value={twoFactorCode}
                onChange={(event) => setTwoFactorCode(event.target.value)}
                className={`${inputClass} text-center font-mono tracking-[0.3em]`}
              />
            </label>
          )}
          {summary && (
            <p className="text-[11px] text-slate-400">
              De {formatBrl(summary.limits.minWithdrawalCents)} a {formatBrl(summary.limits.maxWithdrawalCents)} por saque, até{" "}
              {formatBrl(summary.limits.dailyWithdrawalLimitCents)} por dia.
              {summary.limits.withdrawalsRequireApproval &&
                " O valor fica reservado e o Pix é enviado após aprovação da equipe; se não for aprovado, volta para a carteira."}
            </p>
          )}
        </>
      )}
      <ErrorText message={errorMsg || summaryError} />
      <div className="flex justify-end gap-2.5">
        <button type="button" onClick={closeModal} className={secondaryButton}>
          Voltar
        </button>
        <button
          type="submit"
          disabled={submitting || !summary || unavailable || needsTwoFactorSetup || checkingTwoFactor}
          className={primaryButton}
        >
          {submitting ? "Enviando…" : "Solicitar saque"}
        </button>
      </div>
    </form>
  );
}

// ---------------------------------------------------------------- Sell (list on market)

export function SellItemModal({
  item,
}: {
  item: {
    id: string;
    name: string;
    gameTitle: string;
    priceCents: number;
    bulk?: { itemSlug: string; maxQuantity: number };
  };
}) {
  const { closeModal, pushToast } = usePlatform();
  const { summary, error: summaryError } = useWalletSummary();
  const bulk = item.bulk;
  const [quantityText, setQuantityText] = useState(bulk ? String(bulk.maxQuantity) : "1");
  const quantity = bulk ? Math.max(0, Math.floor(Number(quantityText) || 0)) : 1;
  const [priceText, setPriceText] = useState((item.priceCents / 100).toFixed(2).replace(".", ","));
  const [submitting, setSubmitting] = useState(false);
  const [errorMsg, setErrorMsg] = useState("");

  const limits = summary?.limits;
  const minCents = limits ? Math.ceil((item.priceCents * limits.listingMinPercentOfReference) / 100) : null;
  const maxCents = limits ? Math.floor((item.priceCents * limits.listingMaxPercentOfReference) / 100) : null;
  const priceCents = parseBrlToCents(priceText);
  // Same half-up integer rounding as the API (StorePricing.GetMarketFeeCents).
  const feeCents = priceCents !== null && limits ? Math.floor((priceCents * limits.marketFeePercent + 50) / 100) : null;

  async function handleSubmit(event: FormEvent) {
    event.preventDefault();
    if (priceCents === null || minCents === null || maxCents === null) {
      setErrorMsg("Informe um preço válido, por exemplo 25,00.");
      return;
    }
    if (priceCents < minCents || priceCents > maxCents) {
      setErrorMsg(`O preço deve ficar entre ${formatBrl(minCents)} e ${formatBrl(maxCents)}.`);
      return;
    }
    if (bulk && (quantity < 1 || quantity > bulk.maxQuantity)) {
      setErrorMsg(`Escolha de 1 a ${bulk.maxQuantity} unidades.`);
      return;
    }
    setSubmitting(true);
    setErrorMsg("");
    try {
      if (bulk) {
        await apiFetch<MarketListing[]>("/api/platform/market/listings/bulk", {
          method: "POST",
          body: JSON.stringify({ itemSlug: bulk.itemSlug, quantity, priceCents }),
        });
      } else {
        await apiFetch<MarketListing>("/api/platform/market/listings", {
          method: "POST",
          body: JSON.stringify({ inventoryItemId: item.id, priceCents }),
        });
      }
      notifyWalletChanged();
      pushToast({
        title: bulk ? "Fichas anunciadas" : "Item anunciado",
        body: bulk
          ? `${quantity} × ${item.name} à venda por ${formatBrl(priceCents)} cada.`
          : `${item.name} está à venda por ${formatBrl(priceCents)}.`,
        tone: "success",
      });
      closeModal();
    } catch (err) {
      setErrorMsg(err instanceof Error ? err.message : "Não foi possível anunciar o item.");
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <form onSubmit={handleSubmit} className="space-y-4">
      <ModalHeader badge="MERCADO DE ITENS" title={bulk ? `Pôr ${item.name} no mercado` : `Anunciar ${item.name}`} onClose={closeModal} />
      <div className="flex justify-between rounded-xl border border-slate-800 bg-[#162033] p-3.5 text-xs">
        <span className="text-slate-300">Cotação atual · {item.gameTitle}</span>
        <b className="font-mono-num text-sm text-white">{formatBrl(item.priceCents)}</b>
      </div>
      {bulk && (
        <label className="block space-y-1.5 text-xs text-slate-300">
          <span>Quantidade (você tem {bulk.maxQuantity} livres)</span>
          <input
            inputMode="numeric"
            value={quantityText}
            onChange={(event) => setQuantityText(event.target.value.replace(/\D/g, ""))}
            className={inputClass}
          />
        </label>
      )}
      <label className="block space-y-1.5 text-xs text-slate-300">
        <span>{bulk ? "Preço por unidade (R$)" : "Preço de venda (R$)"}</span>
        <input inputMode="decimal" value={priceText} onChange={(event) => setPriceText(event.target.value)} className={inputClass} />
      </label>
      {limits && minCents !== null && maxCents !== null && (
        <div className="space-y-1.5 rounded-xl border border-slate-800 bg-[#0f1625] p-3 text-[11px] text-slate-300">
          <div className="flex justify-between">
            <span>Taxa da plataforma ({limits.marketFeePercent}%)</span>
            <span className="font-mono-num">{feeCents !== null ? `− ${formatBrl(feeCents)}` : "—"}</span>
          </div>
          <div className="flex justify-between font-bold text-emerald-300">
            <span>{bulk ? `Você recebe na carteira (${quantity} vendidas)` : "Você recebe na carteira"}</span>
            <span className="font-mono-num">
              {priceCents !== null && feeCents !== null ? formatBrl((priceCents - feeCents) * (bulk ? quantity : 1)) : "—"}
            </span>
          </div>
          <p className="pt-1 text-slate-500">
            Preço permitido: {formatBrl(minCents)} a {formatBrl(maxCents)}. O item fica reservado até ser vendido ou você cancelar.
          </p>
        </div>
      )}
      <ErrorText message={errorMsg || summaryError} />
      <div className="flex justify-end gap-2.5">
        <button type="button" onClick={closeModal} className={secondaryButton}>
          Voltar
        </button>
        <button type="submit" disabled={submitting || !limits} className={primaryButton}>
          {submitting ? "Anunciando…" : "Anunciar item"}
        </button>
      </div>
    </form>
  );
}

// ---------------------------------------------------------------- Value history

const chartWidth = 440;
const chartHeight = 160;
const padding = { top: 12, right: 12, bottom: 22, left: 52 };

export function ItemHistoryModal({ slug, name }: { slug: string; name: string }) {
  const { closeModal } = usePlatform();
  const [history, setHistory] = useState<GameItemHistory | null>(null);
  // Moment the history was loaded: the step line extends to it ("now" at load time, stable across renders).
  const [loadedAtMs, setLoadedAtMs] = useState(0);
  const [errorMsg, setErrorMsg] = useState("");
  const [hoverIndex, setHoverIndex] = useState<number | null>(null);

  useEffect(() => {
    let active = true;
    apiFetch<GameItemHistory>(`/api/platform/items/${encodeURIComponent(slug)}/history?days=90`)
      .then((value) => {
        if (!active) return;
        setLoadedAtMs(Date.now());
        setHistory(value);
      })
      .catch((err) => active && setErrorMsg(err instanceof Error ? err.message : "Não foi possível carregar o histórico."));
    return () => {
      active = false;
    };
  }, [slug]);

  // Step chart: the reference value holds until the next change, then jumps. Extended to "now".
  const geometry = useMemo(() => {
    if (!history || history.history.length === 0) return null;
    const points = history.history.map((point) => ({ t: Date.parse(point.recordedAtUtc), v: point.priceCents }));
    const tMin = points[0].t;
    const tMax = Math.max(loadedAtMs, points[points.length - 1].t + 1);
    const values = points.map((point) => point.v);
    const vMin = Math.min(...values) * 0.9;
    const vMax = Math.max(...values) * 1.1;
    const x = (t: number) => padding.left + ((t - tMin) / (tMax - tMin)) * (chartWidth - padding.left - padding.right);
    const y = (v: number) => padding.top + (1 - (v - vMin) / (vMax - vMin || 1)) * (chartHeight - padding.top - padding.bottom);
    let path = `M ${x(points[0].t)} ${y(points[0].v)}`;
    for (let i = 1; i < points.length; i++) {
      path += ` H ${x(points[i].t)} V ${y(points[i].v)}`;
    }
    path += ` H ${x(tMax)}`;
    const ticks = [vMin, (vMin + vMax) / 2, vMax].map((v) => ({ y: y(v), label: formatBrl(Math.round(v)) }));
    return { path, ticks, markers: points.map((point) => ({ cx: x(point.t), cy: y(point.v) })) };
  }, [history, loadedAtMs]);

  const hovered = hoverIndex !== null && history ? history.history[hoverIndex] : null;

  return (
    <div className="space-y-4">
      <ModalHeader badge="COTAÇÃO" title={name} onClose={closeModal} />
      <ErrorText message={errorMsg} />
      {history && (
        <div className="flex items-baseline justify-between text-xs">
          <span className="text-slate-400">
            Cotação atual · {history.item.gameTitle}
          </span>
          <span className="flex items-baseline gap-2">
            <b className="font-mono-num text-lg text-white">{formatBrl(history.item.currentPriceCents)}</b>
            {Math.abs(history.item.change7dPercent) < 0.05 ? (
              <span className="font-mono-num font-bold text-slate-500">0% (7d)</span>
            ) : (
              <span className={`font-mono-num font-bold ${history.item.change7dPercent > 0 ? "text-emerald-400" : "text-rose-400"}`}>
                {history.item.change7dPercent > 0 ? "▲" : "▼"} {formatChangePercent(history.item.change7dPercent)} (7d)
              </span>
            )}
          </span>
        </div>
      )}
      {geometry && history && (
        <div className="relative">
          <svg
            viewBox={`0 0 ${chartWidth} ${chartHeight}`}
            className="w-full"
            role="img"
            aria-label={`Cotação de ${name} nos últimos 90 dias`}
          >
            {geometry.ticks.map((tick) => (
              <g key={tick.y}>
                <line x1={padding.left} x2={chartWidth - padding.right} y1={tick.y} y2={tick.y} stroke="#1f2a3d" strokeWidth={1} />
                <text x={padding.left - 6} y={tick.y + 3} textAnchor="end" fontSize={9} fill="#7c8597">
                  {tick.label}
                </text>
              </g>
            ))}
            <path d={geometry.path} fill="none" stroke="#38bdf8" strokeWidth={2} strokeLinejoin="round" />
            {geometry.markers.map((marker, index) => (
              <g key={index}>
                {/* Hit target larger than the 8px marker. */}
                <circle
                  cx={marker.cx}
                  cy={marker.cy}
                  r={12}
                  fill="transparent"
                  onMouseEnter={() => setHoverIndex(index)}
                  onMouseLeave={() => setHoverIndex(null)}
                />
                <circle
                  cx={marker.cx}
                  cy={marker.cy}
                  r={hoverIndex === index ? 5 : 4}
                  fill="#38bdf8"
                  stroke="#111827"
                  strokeWidth={2}
                  pointerEvents="none"
                />
              </g>
            ))}
          </svg>
          {hovered && (
            <div className="pointer-events-none absolute right-2 top-2 rounded-lg border border-slate-700 bg-[#0f1625] px-2.5 py-1.5 text-[11px] text-slate-200">
              <b className="font-mono-num">{formatBrl(hovered.priceCents)}</b> · {new Date(hovered.recordedAtUtc).toLocaleDateString("pt-BR")}
            </div>
          )}
        </div>
      )}
      {history && (
        <table className="w-full text-[11px]">
          <caption className="pb-1 text-left text-slate-500">Mudanças de cotação</caption>
          <tbody>
            {[...history.history].reverse().map((point) => (
              <tr key={point.recordedAtUtc} className="border-t border-slate-800">
                <td className="py-1.5 text-slate-400">{new Date(point.recordedAtUtc).toLocaleString("pt-BR")}</td>
                <td className="py-1.5 text-slate-400">{priceReasonLabels[point.reason] ?? point.reason}</td>
                <td className="py-1.5 text-right font-mono-num text-slate-100">{formatBrl(point.priceCents)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </div>
  );
}
