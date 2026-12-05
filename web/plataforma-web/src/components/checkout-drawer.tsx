"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useCallback, useEffect, useState } from "react";
import { usePlatform } from "@/components/platform-provider";
import { apiFetch } from "@/lib/platform-api";
import type {
  CartItem,
  StoreCheckoutResult,
  WalletDeposit,
  WalletSummary,
} from "@/lib/platform-types";
import { formatPriceCents, getEffectivePriceCents } from "@/lib/store-catalog";
import { formatBrl, notifyWalletChanged } from "@/lib/wallet";

export type CheckoutStep = "cart" | "payment" | "receipt";
type PaymentMethod = "wallet" | "pix" | "card";

const STEPS: Array<{ id: CheckoutStep; label: string }> = [
  { id: "cart", label: "Carrinho" },
  { id: "payment", label: "Pagamento" },
  { id: "receipt", label: "Recibo" },
];

interface Receipt {
  items: CartItem[];
  totalCents: number;
  method: "free" | PaymentMethod;
  message: string;
}

/**
 * Right-side checkout drawer: cart review, payment (ON FIRE balance or Pix top-up that
 * completes the purchase automatically once confirmed) and receipt.
 */
export function CheckoutDrawer({ initialStep = "cart" }: { initialStep?: CheckoutStep }) {
  const router = useRouter();
  const {
    cart,
    removeFromCart,
    clearCart,
    closeModal,
    pushToast,
    refreshNotifications,
    refreshWishlist,
  } = usePlatform();

  const [step, setStep] = useState<CheckoutStep>(cart.length === 0 ? "cart" : initialStep);
  const [chosenMethod, setMethod] = useState<PaymentMethod | null>(null);
  const [summary, setSummary] = useState<WalletSummary | null>(null);
  const [deposit, setDeposit] = useState<WalletDeposit | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [errorMsg, setErrorMsg] = useState("");
  const [copied, setCopied] = useState(false);
  const [nowMs, setNowMs] = useState(() => Date.now());
  const [receipt, setReceipt] = useState<Receipt | null>(null);

  const totalCents = cart.reduce(
    (acc, item) => acc + getEffectivePriceCents(item.priceCents, item.discountPercent),
    0,
  );
  const isFree = cart.length > 0 && totalCents <= 0;
  const balanceCents = summary?.balanceCents ?? null;
  const missingCents = balanceCents === null ? 0 : Math.max(0, totalCents - balanceCents);
  const pixAmountCents = summary
    ? Math.min(summary.limits.maxDepositCents, Math.max(missingCents, summary.limits.minDepositCents))
    : 0;
  // Defaults to Pix when the balance does not cover the order.
  const method: PaymentMethod =
    chosenMethod ?? (summary && missingCents > 0 && summary.limits.pixAvailable ? "pix" : "wallet");
  const pixPendingId = deposit?.status === "Pending" ? deposit.depositId : null;

  const loadSummary = useCallback(async () => {
    try {
      const next = await apiFetch<WalletSummary>("/api/platform/wallet");
      setSummary(next);
      return next;
    } catch {
      return null;
    }
  }, []);

  useEffect(() => {
    let active = true;
    apiFetch<WalletSummary>("/api/platform/wallet")
      .then((next) => {
        if (active) setSummary(next);
      })
      .catch(() => undefined);
    return () => {
      active = false;
    };
  }, []);

  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === "Escape") closeModal();
    };
    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, [closeModal]);

  const completeCheckout = useCallback(
    async (paymentMethod: "free" | "wallet", shownMethod: Receipt["method"]) => {
      const items = [...cart];
      setSubmitting(true);
      setErrorMsg("");
      try {
        const result = await apiFetch<StoreCheckoutResult>("/api/platform/store/checkout", {
          method: "POST",
          body: JSON.stringify({ gameSlugs: items.map((item) => item.slug), paymentMethod }),
        });
        clearCart();
        notifyWalletChanged();
        void refreshNotifications();
        void refreshWishlist();
        setReceipt({ items, totalCents: result.totalCents, method: shownMethod, message: result.message });
        setStep("receipt");
        pushToast({ title: "Compra concluída!", body: result.message, tone: "success" });
      } catch (err) {
        setErrorMsg(err instanceof Error ? err.message : "Não foi possível concluir o pedido no momento.");
      } finally {
        setSubmitting(false);
      }
    },
    [cart, clearCart, pushToast, refreshNotifications, refreshWishlist],
  );

  useEffect(() => {
    if (!pixPendingId) return;
    const timer = window.setInterval(() => setNowMs(Date.now()), 1000);
    return () => window.clearInterval(timer);
  }, [pixPendingId]);

  // Poll the Pix top-up; once the bank confirms it the purchase is paid with the new balance.
  useEffect(() => {
    if (!pixPendingId) return;
    let active = true;
    const timer = window.setInterval(async () => {
      try {
        const current = await apiFetch<WalletDeposit>(
          `/api/platform/wallet/deposits/${encodeURIComponent(pixPendingId)}`,
        );
        if (!active || current.status === "Pending") return;
        setDeposit(current);
        if (current.status === "Completed") {
          notifyWalletChanged();
          await loadSummary();
          if (active) await completeCheckout("wallet", "pix");
        }
      } catch {
        // Temporary failure: keep polling, the credit happens server-side anyway.
      }
    }, 4000);
    return () => {
      active = false;
      window.clearInterval(timer);
    };
  }, [pixPendingId, completeCheckout, loadSummary]);

  async function createPix() {
    if (!summary || pixAmountCents <= 0) return;
    setSubmitting(true);
    setErrorMsg("");
    try {
      const created = await apiFetch<WalletDeposit>("/api/platform/wallet/deposits", {
        method: "POST",
        body: JSON.stringify({ amountCents: pixAmountCents }),
      });
      setNowMs(Date.now());
      setDeposit(created);
    } catch (err) {
      setErrorMsg(err instanceof Error ? err.message : "Não foi possível gerar o Pix.");
    } finally {
      setSubmitting(false);
    }
  }

  async function copyPix() {
    if (!deposit?.pix) return;
    try {
      await navigator.clipboard.writeText(deposit.pix.brCode);
      setCopied(true);
      window.setTimeout(() => setCopied(false), 2500);
    } catch {
      setErrorMsg("Não foi possível copiar automaticamente. Selecione o código e copie manualmente.");
    }
  }

  const stepIndex = STEPS.findIndex((item) => item.id === step);

  return (
    <div
      className="fixed inset-0 z-[60] flex justify-end bg-[#0A0E17]/75 backdrop-blur-xs"
      onMouseDown={(event) => {
        if (event.target === event.currentTarget) closeModal();
      }}
    >
      <aside
        role="dialog"
        aria-modal="true"
        aria-label="Finalizar compra"
        className="flex h-full w-full max-w-[420px] flex-col border-l border-slate-800 bg-[#111827] text-slate-100 shadow-2xl"
      >
        <header className="space-y-3 border-b border-slate-800 px-6 py-5">
          <div className="flex items-center justify-between">
            <h2 className="font-display text-xl font-extrabold">
              {step === "receipt" ? "Compra concluída" : "Finalizar compra"}
            </h2>
            <button
              type="button"
              onClick={closeModal}
              aria-label="Fechar"
              className="rounded-lg px-2 py-1 text-slate-400 hover:bg-slate-800 hover:text-white"
            >
              ✕
            </button>
          </div>
          <ol className="flex items-center gap-3 text-[11px]">
            {STEPS.map((item, idx) => {
              const done = idx < stepIndex;
              const current = idx === stepIndex;
              return (
                <li key={item.id} className="flex items-center gap-1.5">
                  <span
                    className={`flex h-5 w-5 items-center justify-center rounded-full text-[10px] font-extrabold ${
                      done || current ? "bg-sky-400 text-slate-950" : "bg-[#162033] text-slate-500"
                    }`}
                  >
                    {done ? "✓" : idx + 1}
                  </span>
                  <span className={current ? "font-bold text-white" : "text-slate-500"}>{item.label}</span>
                </li>
              );
            })}
          </ol>
        </header>

        <div className="flex-1 space-y-4 overflow-y-auto px-6 py-5">
          {step === "cart" &&
            (cart.length === 0 ? (
              <div className="rounded-2xl border border-dashed border-slate-700 p-6 text-center">
                <p className="text-sm font-semibold text-slate-200">Seu carrinho está vazio</p>
                <p className="mt-1 text-xs text-slate-400">Explore a loja e adicione jogos para o navegador ou PC.</p>
                <Link
                  href="/loja"
                  onClick={closeModal}
                  className="mt-4 inline-block rounded-xl bg-sky-400 px-4 py-2 text-xs font-bold text-slate-950"
                >
                  Explorar a loja
                </Link>
              </div>
            ) : (
              cart.map((item) => (
                <div
                  key={item.id}
                  className="flex items-center justify-between gap-3 rounded-xl border border-slate-800 bg-[#162033] p-3"
                >
                  <div className="min-w-0">
                    <p className="truncate text-sm font-bold">{item.title}</p>
                    <p className="text-[11px] text-slate-400">{item.subtitle}</p>
                  </div>
                  <div className="shrink-0 text-right">
                    <p className="font-mono-num text-sm font-bold">
                      {formatPriceCents(item.priceCents, item.discountPercent)}
                    </p>
                    <button
                      type="button"
                      onClick={() => removeFromCart(item.id)}
                      className="text-[11px] text-rose-400 hover:underline"
                    >
                      Remover
                    </button>
                  </div>
                </div>
              ))
            ))}

          {step === "payment" && (
            <>
              <div className="space-y-2">
                {cart.map((item) => (
                  <div
                    key={item.id}
                    className="flex items-center justify-between gap-3 rounded-xl bg-[#162033] px-3 py-2.5 text-xs"
                  >
                    <span className="truncate font-semibold">{item.title}</span>
                    <span className="font-mono-num">{formatPriceCents(item.priceCents, item.discountPercent)}</span>
                  </div>
                ))}
              </div>

              {!deposit && (
                <div className="grid grid-cols-3 gap-2" role="radiogroup" aria-label="Forma de pagamento">
                  {(
                    [
                      { id: "wallet", label: "Saldo 🪙", disabled: false },
                      { id: "pix", label: "Pix", disabled: summary ? !summary.limits.pixAvailable : false },
                      { id: "card", label: "Cartão", disabled: true },
                    ] as const
                  ).map((option) => (
                    <button
                      key={option.id}
                      type="button"
                      role="radio"
                      aria-checked={method === option.id}
                      disabled={option.disabled}
                      onClick={() => setMethod(option.id)}
                      className={`rounded-xl border py-2.5 text-xs font-bold transition disabled:cursor-not-allowed disabled:opacity-40 ${
                        method === option.id
                          ? "border-sky-400 bg-sky-400/10 text-sky-300"
                          : "border-slate-700 bg-[#0A0E17] text-slate-300 hover:border-slate-500"
                      }`}
                    >
                      {option.label}
                      {option.id === "card" && <span className="block text-[9px] font-semibold">em breve</span>}
                    </button>
                  ))}
                </div>
              )}

              {method === "wallet" && !deposit && (
                <div className="space-y-2 rounded-2xl border border-slate-800 bg-[#0A0E17] p-4 text-xs">
                  <div className="flex justify-between">
                    <span className="text-slate-400">Seu saldo ON FIRE</span>
                    <b className="font-mono-num text-sm">{balanceCents === null ? "…" : formatBrl(balanceCents)}</b>
                  </div>
                  <div className="flex justify-between">
                    <span className="text-slate-400">Saldo após a compra</span>
                    <b className={`font-mono-num text-sm ${missingCents > 0 ? "text-rose-300" : "text-emerald-400"}`}>
                      {balanceCents === null ? "…" : formatBrl(balanceCents - totalCents)}
                    </b>
                  </div>
                  {missingCents > 0 && (
                    <p className="rounded-xl border border-amber-700/50 bg-amber-950/30 p-2.5 text-[11px] text-amber-200">
                      Faltam <b>{formatBrl(missingCents)}</b>. Use o Pix: a compra é concluída sozinha quando o
                      pagamento for aprovado.
                    </p>
                  )}
                </div>
              )}

              {method === "pix" && !deposit && (
                <div className="space-y-2 rounded-2xl border border-slate-800 bg-[#0A0E17] p-4 text-xs text-slate-300">
                  <p>
                    Vamos gerar um Pix de <b className="font-mono-num text-white">{formatBrl(pixAmountCents)}</b>. Quando
                    o banco aprovar, o valor entra no seu saldo e a compra é concluída automaticamente.
                  </p>
                  {summary && pixAmountCents > missingCents && (
                    <p className="text-[11px] text-slate-500">
                      A recarga mínima é {formatBrl(summary.limits.minDepositCents)}; o que sobrar fica no seu saldo.
                    </p>
                  )}
                </div>
              )}

              {deposit && (
                <div className="space-y-3 rounded-2xl border border-slate-800 bg-[#0A0E17] p-4">
                  {deposit.status === "Pending" && deposit.pix ? (
                    <>
                      {deposit.pix.qrCodeImageUrl && (
                        <div className="flex justify-center">
                          {/* Per-charge image hosted by the Pix provider; not routed through next/image. */}
                          {/* eslint-disable-next-line @next/next/no-img-element */}
                          <img
                            src={deposit.pix.qrCodeImageUrl}
                            alt="QR Code Pix"
                            width={184}
                            height={184}
                            className="h-46 w-46 rounded-xl bg-white p-2"
                          />
                        </div>
                      )}
                      <PixTimer expiresAtUtc={deposit.expiresAtUtc} nowMs={nowMs} />
                      <div className="flex items-center gap-2 rounded-xl bg-[#162033] p-2">
                        <input
                          readOnly
                          value={deposit.pix.brCode}
                          onFocus={(event) => event.currentTarget.select()}
                          aria-label="Pix copia e cola"
                          className="min-w-0 flex-1 bg-transparent font-mono text-[11px] text-slate-300 outline-none"
                        />
                        <button
                          type="button"
                          onClick={() => void copyPix()}
                          className="shrink-0 rounded-lg border border-slate-700 px-2.5 py-1 text-[11px] font-bold text-slate-200 hover:border-sky-400"
                        >
                          {copied ? "Copiado ✓" : "Copiar"}
                        </button>
                      </div>
                    </>
                  ) : deposit.status === "Completed" ? (
                    <p className="text-center text-xs text-emerald-300">
                      {submitting ? "Pix aprovado! Concluindo sua compra…" : "Pix aprovado. O valor já está no seu saldo."}
                    </p>
                  ) : (
                    <div className="space-y-2 text-center text-xs text-amber-200">
                      <p>O Pix {deposit.status === "Expired" ? "expirou" : "não foi concluído"}.</p>
                      <button
                        type="button"
                        onClick={() => setDeposit(null)}
                        className="rounded-xl border border-slate-700 px-3 py-1.5 text-[11px] font-bold text-slate-200"
                      >
                        Gerar novo Pix
                      </button>
                    </div>
                  )}
                </div>
              )}
            </>
          )}

          {step === "receipt" && receipt && (
            <div className="space-y-4">
              <div className="flex flex-col items-center gap-2 rounded-2xl border border-emerald-700/50 bg-emerald-950/20 p-5 text-center">
                <span className="flex h-12 w-12 items-center justify-center rounded-full bg-emerald-400 text-xl font-black text-slate-950">
                  ✓
                </span>
                <p className="text-sm font-bold text-emerald-300">{receipt.message}</p>
                <p className="text-[11px] text-slate-400">Os jogos já estão na sua Biblioteca.</p>
              </div>
              <div className="space-y-2 rounded-2xl border border-slate-800 bg-[#0A0E17] p-4 text-xs">
                {receipt.items.map((item) => (
                  <div key={item.id} className="flex justify-between gap-3">
                    <span className="truncate">{item.title}</span>
                    <span className="font-mono-num">{formatPriceCents(item.priceCents, item.discountPercent)}</span>
                  </div>
                ))}
                <div className="flex justify-between border-t border-slate-800 pt-2 font-bold">
                  <span>Total pago</span>
                  <span className="font-mono-num">{formatBrl(receipt.totalCents)}</span>
                </div>
                <p className="text-[11px] text-slate-500">
                  Pago com{" "}
                  {receipt.method === "free" ? "pedido gratuito" : receipt.method === "pix" ? "Pix" : "saldo ON FIRE"}.
                </p>
              </div>
            </div>
          )}

          {errorMsg && (
            <p className="rounded-xl border border-rose-800 bg-rose-950/50 px-3 py-2 text-xs text-rose-300">{errorMsg}</p>
          )}
        </div>

        <footer className="space-y-3 border-t border-slate-800 px-6 py-5">
          {step !== "receipt" && cart.length > 0 && (
            <div className="flex items-center justify-between">
              <span className="text-sm text-slate-400">Total</span>
              <span className="font-display text-2xl font-extrabold">{formatBrl(totalCents)}</span>
            </div>
          )}

          {step === "cart" && cart.length > 0 && (
            <button
              type="button"
              disabled={submitting}
              onClick={() => (isFree ? void completeCheckout("free", "free") : setStep("payment"))}
              className="w-full rounded-xl bg-orange-500 py-3 text-sm font-extrabold text-slate-950 hover:bg-orange-400 disabled:opacity-50"
            >
              {isFree ? (submitting ? "Liberando…" : "Resgatar grátis (R$ 0,00)") : "Ir para o pagamento"}
            </button>
          )}

          {step === "payment" && method === "wallet" && !deposit && (
            <button
              type="button"
              disabled={submitting || balanceCents === null || missingCents > 0 || cart.length === 0}
              onClick={() => void completeCheckout("wallet", "wallet")}
              className="w-full rounded-xl bg-orange-500 py-3 text-sm font-extrabold text-slate-950 hover:bg-orange-400 disabled:opacity-50"
            >
              {submitting ? "Processando…" : `Pagar ${formatBrl(totalCents)} com saldo`}
            </button>
          )}

          {step === "payment" && method === "pix" && !deposit && (
            <button
              type="button"
              disabled={submitting || !summary || cart.length === 0}
              onClick={() => void createPix()}
              className="w-full rounded-xl bg-sky-400 py-3 text-sm font-extrabold text-slate-950 hover:bg-sky-300 disabled:opacity-50"
            >
              {submitting ? "Gerando Pix…" : `Gerar Pix de ${formatBrl(pixAmountCents)}`}
            </button>
          )}

          {step === "payment" && deposit?.status === "Pending" && (
            <p className="flex items-start gap-2 rounded-xl border border-amber-700/50 bg-amber-950/30 p-3 text-[11px] text-amber-200">
              <span className="mt-0.5 h-2 w-2 shrink-0 animate-pulse rounded-full bg-amber-300" />
              Aguardando o pagamento… esta tela muda sozinha quando o Pix for aprovado. Se fechar, o valor entra no seu
              saldo e você conclui a compra depois.
            </p>
          )}

          {step === "payment" && !deposit && (
            <button
              type="button"
              onClick={() => setStep("cart")}
              className="w-full rounded-xl border border-slate-700 py-2.5 text-xs font-semibold text-slate-300 hover:bg-slate-800"
            >
              Voltar ao carrinho
            </button>
          )}

          {step === "receipt" && (
            <div className="grid grid-cols-2 gap-2">
              <button
                type="button"
                onClick={closeModal}
                className="rounded-xl border border-slate-700 py-2.5 text-xs font-semibold text-slate-300 hover:bg-slate-800"
              >
                Continuar na loja
              </button>
              <button
                type="button"
                onClick={() => {
                  closeModal();
                  router.push("/biblioteca");
                }}
                className="rounded-xl bg-orange-500 py-2.5 text-xs font-extrabold text-slate-950 hover:bg-orange-400"
              >
                Ir para a Biblioteca
              </button>
            </div>
          )}
        </footer>
      </aside>
    </div>
  );
}

function PixTimer({ expiresAtUtc, nowMs }: { expiresAtUtc: string | null; nowMs: number }) {
  const expiresAtMs = expiresAtUtc ? Date.parse(expiresAtUtc) : null;
  if (expiresAtMs === null) return null;
  const remaining = Math.max(0, Math.floor((expiresAtMs - nowMs) / 1000));
  return (
    <p className="text-center font-mono-num text-xs font-bold text-amber-300">
      Expira em {Math.floor(remaining / 60)}:{String(remaining % 60).padStart(2, "0")}
    </p>
  );
}
