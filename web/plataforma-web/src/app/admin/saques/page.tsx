"use client";

import { useCallback, useEffect, useState } from "react";
import { usePlatform } from "@/components/platform-provider";
import { apiFetch } from "@/lib/platform-api";
import type {
  AdminWithdrawal,
  WalletSummary,
  WalletWithdrawal,
  WalletWithdrawalStatus,
} from "@/lib/platform-types";
import { formatBrl, withdrawalStatusLabels } from "@/lib/wallet";

const statusTabs: WalletWithdrawalStatus[] = ["PendingApproval", "RequiresReview", "Completed", "Rejected", "Failed"];

type Drafts = Record<string, { endToEndId: string; reason: string }>;

export default function AdminWithdrawalsPage() {
  const { pushToast } = usePlatform();
  const [status, setStatus] = useState<WalletWithdrawalStatus>("PendingApproval");
  const [items, setItems] = useState<AdminWithdrawal[]>([]);
  const [payoutMode, setPayoutMode] = useState<"Manual" | "WooviPanel" | "Woovi">("Manual");
  const [state, setState] = useState<"loading" | "ready" | "forbidden" | "error">("loading");
  const [errorMsg, setErrorMsg] = useState("");
  const [drafts, setDrafts] = useState<Drafts>({});
  const [confirmKey, setConfirmKey] = useState<string | null>(null);
  const [busyId, setBusyId] = useState<string | null>(null);

  const load = useCallback(async (nextStatus: WalletWithdrawalStatus) => {
    try {
      const response = await fetch(`/api/platform/admin/wallet/withdrawals?status=${nextStatus}`, { cache: "no-store" });
      // The API answers 403 (empty body) when the account lacks the Admin role.
      if (response.status === 403) {
        setState("forbidden");
        return;
      }
      if (!response.ok) {
        throw new Error(`Não foi possível carregar os saques (HTTP ${response.status}).`);
      }
      const [list, summary] = await Promise.all([
        response.json() as Promise<AdminWithdrawal[]>,
        apiFetch<WalletSummary>("/api/platform/wallet"),
      ]);
      setItems(list);
      setPayoutMode(summary.limits.payoutMode);
      setState("ready");
    } catch (err) {
      setErrorMsg(err instanceof Error ? err.message : "Não foi possível carregar os saques.");
      setState("error");
    }
  }, []);

  useEffect(() => {
    const timer = window.setTimeout(() => void load(status), 0);
    return () => window.clearTimeout(timer);
  }, [load, status]);

  function draft(id: string) {
    return drafts[id] ?? { endToEndId: "", reason: "" };
  }

  function setDraft(id: string, patch: Partial<{ endToEndId: string; reason: string }>) {
    setDrafts((current) => ({ ...current, [id]: { ...draft(id), ...patch } }));
  }

  async function act(item: AdminWithdrawal, action: "approve" | "reject") {
    const key = `${action}:${item.withdrawalId}`;
    if (confirmKey !== key) {
      setConfirmKey(key);
      return;
    }
    setConfirmKey(null);
    setBusyId(item.withdrawalId);
    try {
      const body =
        action === "approve"
          ? { endToEndId: draft(item.withdrawalId).endToEndId.trim() || null }
          : { reason: draft(item.withdrawalId).reason.trim() || null };
      const result = await apiFetch<WalletWithdrawal>(
        `/api/platform/admin/wallet/withdrawals/${encodeURIComponent(item.withdrawalId)}/${action}`,
        { method: "POST", body: JSON.stringify(body) },
      );
      pushToast({
        title: action === "approve" ? "Saque concluído" : "Saque recusado",
        body:
          action === "approve"
            ? `${formatBrl(item.amountCents)} · ${withdrawalStatusLabels[result.status]}.`
            : `${formatBrl(item.amountCents)} devolvidos à carteira do jogador.`,
        tone: action === "approve" ? "success" : "info",
      });
      await load(status);
    } catch (err) {
      pushToast({
        title: "Não foi possível concluir",
        body: err instanceof Error ? err.message : "Tente novamente.",
        tone: "error",
      });
    } finally {
      setBusyId(null);
    }
  }

  async function copyKey(key: string) {
    try {
      await navigator.clipboard.writeText(key);
      pushToast({ title: "Chave Pix copiada", tone: "info" });
    } catch {
      pushToast({ title: "Copie a chave manualmente", body: key, tone: "warning" });
    }
  }

  if (state === "forbidden") {
    return (
      <div className="rounded-2xl border border-slate-800 bg-[#111827] p-8 text-sm text-slate-300">
        Esta área é restrita a administradores. Peça a um administrador para dar o papel <b>Admin</b> à sua conta.
      </div>
    );
  }

  return (
    <div className="space-y-6">
      <section className="space-y-2 rounded-3xl border border-slate-800 bg-[#111827] p-6 md:p-8">
        <h1 className="font-display text-3xl font-extrabold text-white">Saques</h1>
        <p className="max-w-3xl text-xs text-slate-300">
          {payoutMode === "Manual" ? (
            <>
              <b>Modo manual:</b> faça o Pix no painel da Woovi para a chave abaixo e depois clique em{" "}
              <b>Marcar como pago</b> (o código E2E do Pix é opcional, mas ajuda na conciliação). O valor já saiu
              do saldo do jogador quando ele pediu o saque.
            </>
          ) : payoutMode === "WooviPanel" ? (
            <>
              <b>Aprovação no painel da Woovi:</b> cada saque vira um pagamento pendente no painel da Woovi (aba
              Pagamentos). Aprove ou remova lá; a plataforma conclui o saque ou devolve o valor ao receber o aviso da
              Woovi. Saques antigos que ainda estão aqui podem ser enviados para o painel pelo botão abaixo.
            </>
          ) : (
            <>
              <b>Modo automático:</b> ao aprovar, a plataforma pede à Woovi para enviar o Pix e conclui o saque
              quando o banco confirmar.
            </>
          )}{" "}
          Recusar devolve o valor para a carteira do jogador.
        </p>
      </section>

      <div className="flex flex-wrap gap-2 text-xs font-bold">
        {statusTabs.map((tab) => (
          <button
            key={tab}
            type="button"
            onClick={() => {
              setState("loading");
              setStatus(tab);
            }}
            className={`rounded-xl px-4 py-2.5 ${
              status === tab
                ? "border border-sky-400/50 bg-[#162033] text-sky-400"
                : "border border-slate-800 bg-[#111827] text-slate-400"
            }`}
          >
            {withdrawalStatusLabels[tab]}
          </button>
        ))}
      </div>

      {state === "error" && (
        <p className="rounded-xl border border-rose-800 bg-rose-950/50 px-4 py-3 text-xs text-rose-300">{errorMsg}</p>
      )}
      {state === "ready" && items.length === 0 && <p className="text-xs text-slate-400">Nenhum saque nesta situação.</p>}

      <div className="space-y-4">
        {items.map((item) => {
          const pending = item.status === "PendingApproval";
          const busy = busyId === item.withdrawalId;
          const salesHeavy = item.marketSalesLast30DaysCents >= item.amountCents;
          return (
            <article key={item.withdrawalId} className="space-y-4 rounded-2xl border border-slate-800 bg-[#111827] p-5">
              <div className="flex flex-wrap items-start justify-between gap-3">
                <div>
                  <b className="font-mono-num text-2xl text-white">{formatBrl(item.amountCents)}</b>
                  <p className="text-xs text-slate-400">
                    {item.playerName ?? "Sem gamertag"} · {item.email ?? "sem e-mail"} · pedido em{" "}
                    {new Date(item.createdAtUtc).toLocaleString("pt-BR")}
                  </p>
                </div>
                <span className="rounded-full border border-slate-700 bg-[#162033] px-3 py-1 text-[11px] font-bold text-slate-200">
                  {withdrawalStatusLabels[item.status]}
                </span>
              </div>

              <div className="flex flex-wrap items-center gap-2 rounded-xl border border-slate-800 bg-[#0f1625] p-3 text-xs">
                <span className="font-bold text-slate-400">{item.pixKeyType}</span>
                <span className="font-mono text-sm text-white">{item.pixKey}</span>
                <button type="button" onClick={() => void copyKey(item.pixKey)} className="ml-auto rounded-lg border border-slate-700 px-3 py-1.5 font-bold text-sky-300">
                  Copiar chave
                </button>
              </div>

              <dl className="grid gap-3 text-xs sm:grid-cols-3">
                <div className="rounded-xl border border-slate-800 p-3">
                  <dt className="text-slate-400">Saldo atual do jogador</dt>
                  <dd className="font-mono-num text-sm font-bold text-white">{formatBrl(item.currentBalanceCents)}</dd>
                </div>
                <div className="rounded-xl border border-slate-800 p-3">
                  <dt className="text-slate-400">Recargas Pix (30 dias)</dt>
                  <dd className="font-mono-num text-sm font-bold text-white">{formatBrl(item.depositedLast30DaysCents)}</dd>
                </div>
                <div className={`rounded-xl border p-3 ${salesHeavy ? "border-amber-700 bg-amber-950/30" : "border-slate-800"}`}>
                  <dt className="text-slate-400">Vendas no mercado (30 dias)</dt>
                  <dd className="font-mono-num text-sm font-bold text-white">{formatBrl(item.marketSalesLast30DaysCents)}</dd>
                  {salesHeavy && (
                    <dd className="pt-1 text-[11px] text-amber-300">
                      O saque vem principalmente de vendas: confira se não são vendas combinadas entre contas.
                    </dd>
                  )}
                </div>
              </dl>

              {item.failureReason && <p className="text-xs text-rose-300">{item.failureReason}</p>}

              {pending && (
                <div className="grid gap-3 md:grid-cols-2">
                  <div className="space-y-2">
                    {payoutMode === "Manual" && (
                      <input
                        value={draft(item.withdrawalId).endToEndId}
                        onChange={(event) => setDraft(item.withdrawalId, { endToEndId: event.target.value })}
                        placeholder="Código E2E do Pix (opcional)"
                        className="w-full rounded-xl border border-slate-700 bg-[#0f1625] px-3 py-2 text-xs text-slate-100 outline-none focus:border-sky-400"
                      />
                    )}
                    <button
                      type="button"
                      disabled={busy}
                      onClick={() => void act(item, "approve")}
                      className="w-full rounded-xl bg-emerald-500 px-4 py-2 text-xs font-extrabold text-slate-950 hover:bg-emerald-400 disabled:opacity-50"
                    >
                      {busy
                        ? "Processando…"
                        : confirmKey === `approve:${item.withdrawalId}`
                          ? payoutMode === "Manual"
                            ? `Confirmar: já paguei ${formatBrl(item.amountCents)} na Woovi`
                            : payoutMode === "WooviPanel"
                              ? `Confirmar: criar pagamento de ${formatBrl(item.amountCents)} na Woovi`
                              : `Confirmar envio de ${formatBrl(item.amountCents)}`
                          : payoutMode === "Manual"
                            ? "Marcar como pago"
                            : payoutMode === "WooviPanel"
                              ? "Enviar para aprovação na Woovi"
                              : "Aprovar e enviar Pix"}
                    </button>
                  </div>
                  <div className="space-y-2">
                    <input
                      value={draft(item.withdrawalId).reason}
                      onChange={(event) => setDraft(item.withdrawalId, { reason: event.target.value })}
                      placeholder="Motivo da recusa (aparece para o jogador)"
                      className="w-full rounded-xl border border-slate-700 bg-[#0f1625] px-3 py-2 text-xs text-slate-100 outline-none focus:border-sky-400"
                    />
                    <button
                      type="button"
                      disabled={busy}
                      onClick={() => void act(item, "reject")}
                      className="w-full rounded-xl border border-rose-700 px-4 py-2 text-xs font-extrabold text-rose-300 disabled:opacity-50"
                    >
                      {confirmKey === `reject:${item.withdrawalId}` ? "Confirmar recusa e devolver o valor" : "Recusar"}
                    </button>
                  </div>
                </div>
              )}
            </article>
          );
        })}
      </div>
    </div>
  );
}
