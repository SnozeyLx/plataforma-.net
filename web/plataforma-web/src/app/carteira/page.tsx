"use client";

import { useCallback, useEffect, useState } from "react";
import { usePlatform } from "@/components/platform-provider";
import { apiFetch } from "@/lib/platform-api";
import type {
  GameItem,
  Inventory,
  MarketListing,
  WalletPurchaseResult,
  WalletSummary,
  WalletTransaction,
  WalletWithdrawal,
} from "@/lib/platform-types";
import {
  formatBrl,
  formatChangePercent,
  formatSignedBrl,
  notifyWalletChanged,
  transactionTypeLabels,
  WALLET_CHANGED_EVENT,
  withdrawalStatusLabels,
} from "@/lib/wallet";

type WalletTab = "market" | "inventory" | "statement" | "withdrawals";

const tabs: { id: WalletTab; label: string }[] = [
  { id: "market", label: "Mercado" },
  { id: "inventory", label: "Meu inventário" },
  { id: "statement", label: "Extrato" },
  { id: "withdrawals", label: "Saques" },
];

function ChangeBadge({ percent }: { percent: number }) {
  if (Math.abs(percent) < 0.05) {
    return <span className="font-mono-num text-xs font-bold text-slate-500">0% (7d)</span>;
  }
  const up = percent > 0;
  return (
    <span className={`font-mono-num text-xs font-bold ${up ? "text-emerald-400" : "text-rose-400"}`}>
      {up ? "▲" : "▼"} {formatChangePercent(percent)} (7d)
    </span>
  );
}

function ItemThumb({ imageUrl, name }: { imageUrl: string | null; name: string }) {
  return imageUrl ? (
    // eslint-disable-next-line @next/next/no-img-element
    <img src={imageUrl} alt="" className="h-12 w-12 shrink-0 rounded-xl bg-[#0f1625] object-cover" />
  ) : (
    <span
      aria-hidden="true"
      className="flex h-12 w-12 shrink-0 items-center justify-center rounded-xl bg-[#162033] text-lg font-extrabold text-sky-300"
    >
      {name.slice(0, 1)}
    </span>
  );
}

export default function WalletMarketPage() {
  const { openModal, pushToast, refreshNotifications } = usePlatform();
  const [tab, setTab] = useState<WalletTab>("market");
  const [summary, setSummary] = useState<WalletSummary | null>(null);
  const [items, setItems] = useState<GameItem[]>([]);
  const [listings, setListings] = useState<MarketListing[]>([]);
  const [inventory, setInventory] = useState<Inventory | null>(null);
  const [transactions, setTransactions] = useState<WalletTransaction[]>([]);
  const [hasMoreTransactions, setHasMoreTransactions] = useState(false);
  const [withdrawals, setWithdrawals] = useState<WalletWithdrawal[]>([]);
  const [loadError, setLoadError] = useState("");
  const [busyKey, setBusyKey] = useState<string | null>(null);
  const [confirmKey, setConfirmKey] = useState<string | null>(null);

  const reload = useCallback(async () => {
    try {
      const [nextSummary, nextItems, nextListings, nextInventory, nextTransactions, nextWithdrawals] =
        await Promise.all([
          apiFetch<WalletSummary>("/api/platform/wallet"),
          apiFetch<GameItem[]>("/api/platform/items"),
          apiFetch<MarketListing[]>("/api/platform/market/listings"),
          apiFetch<Inventory>("/api/platform/inventory"),
          apiFetch<WalletTransaction[]>("/api/platform/wallet/transactions?limit=30"),
          apiFetch<WalletWithdrawal[]>("/api/platform/wallet/withdrawals"),
        ]);
      setSummary(nextSummary);
      setItems(nextItems);
      setListings(nextListings);
      setInventory(nextInventory);
      setTransactions(nextTransactions);
      setHasMoreTransactions(nextTransactions.length === 30);
      setWithdrawals(nextWithdrawals);
      setLoadError("");
    } catch (err) {
      setLoadError(err instanceof Error ? err.message : "Não foi possível carregar a carteira.");
    }
  }, []);

  useEffect(() => {
    const initial = window.setTimeout(() => void reload(), 0);
    const onChanged = () => void reload();
    window.addEventListener(WALLET_CHANGED_EVENT, onChanged);
    return () => {
      window.clearTimeout(initial);
      window.removeEventListener(WALLET_CHANGED_EVENT, onChanged);
    };
  }, [reload]);

  async function loadMoreTransactions() {
    const last = transactions[transactions.length - 1];
    if (!last) return;
    const older = await apiFetch<WalletTransaction[]>(
      `/api/platform/wallet/transactions?limit=30&before=${encodeURIComponent(last.createdAtUtc)}`,
    );
    setTransactions((current) => [...current, ...older]);
    setHasMoreTransactions(older.length === 30);
  }

  /** Runs a money-moving action after a second click on the same button. */
  async function confirmThen(key: string, action: () => Promise<void>) {
    if (confirmKey !== key) {
      setConfirmKey(key);
      return;
    }
    setConfirmKey(null);
    setBusyKey(key);
    try {
      await action();
      notifyWalletChanged();
      void refreshNotifications();
    } catch (err) {
      pushToast({
        title: "Não foi possível concluir",
        body: err instanceof Error ? err.message : "Tente novamente.",
        tone: "error",
      });
    } finally {
      setBusyKey(null);
    }
  }

  const buyFromStore = (item: GameItem) =>
    confirmThen(`store:${item.slug}`, async () => {
      const result = await apiFetch<WalletPurchaseResult>(
        `/api/platform/items/${encodeURIComponent(item.slug)}/purchase`,
        { method: "POST" },
      );
      pushToast({
        title: "Item comprado",
        body: `${item.name} está no seu inventário. Saldo: ${formatBrl(result.balanceCents)}.`,
        tone: "success",
      });
    });

  const buyListing = (listing: MarketListing) =>
    confirmThen(`listing:${listing.listingId}`, async () => {
      const result = await apiFetch<WalletPurchaseResult>(
        `/api/platform/market/listings/${encodeURIComponent(listing.listingId)}/buy`,
        { method: "POST" },
      );
      pushToast({
        title: "Compra concluída",
        body: `${listing.itemName} é seu. Saldo: ${formatBrl(result.balanceCents)}.`,
        tone: "success",
      });
    });

  const cancelListing = (listingId: string) =>
    confirmThen(`cancel:${listingId}`, async () => {
      await apiFetch<MarketListing>(`/api/platform/market/listings/${encodeURIComponent(listingId)}`, {
        method: "DELETE",
      });
      pushToast({ title: "Anúncio cancelado", body: "O item voltou para o seu inventário.", tone: "info" });
    });

  function buttonLabel(key: string, idle: string, confirm: string) {
    if (busyKey === key) return "Processando…";
    return confirmKey === key ? confirm : idle;
  }

  const limits = summary?.limits;

  return (
    <div className="space-y-6">
      <section className="flex flex-wrap items-center justify-between gap-4 rounded-3xl border border-slate-800 bg-[#111827] p-6 md:p-8">
        <div className="space-y-2">
          <h1 className="font-display text-3xl font-extrabold text-white">Carteira &amp; Mercado de Itens</h1>
          <p className="max-w-2xl text-xs text-slate-300">
            Adicione saldo via Pix, compre jogos e itens, acompanhe o valor do seu inventário e venda itens para
            outros jogadores{limits ? ` (taxa de ${limits.marketFeePercent}% sobre a venda)` : ""}.
          </p>
        </div>

        <div className="flex flex-wrap gap-3">
          <div className="rounded-2xl border border-slate-700 bg-[#162033] p-5 text-right">
            <span className="text-[11px] font-bold text-slate-400">SALDO NA CARTEIRA</span>
            <b className="font-mono-num block text-3xl font-extrabold text-emerald-400">
              {summary ? formatBrl(summary.balanceCents) : "…"}
            </b>
            {summary && summary.pendingWithdrawalCents > 0 && (
              <span className="block text-[11px] text-amber-300">
                {formatBrl(summary.pendingWithdrawalCents)} reservados em saques
              </span>
            )}
            <div className="mt-3 flex justify-end gap-2">
              <button
                type="button"
                disabled={!limits?.pixAvailable}
                onClick={() => openModal({ kind: "wallet-deposit" })}
                className="rounded-xl bg-sky-400 px-3.5 py-2 text-xs font-extrabold text-slate-950 disabled:opacity-50"
              >
                + Adicionar saldo (Pix)
              </button>
              <button
                type="button"
                disabled={!limits?.withdrawalsEnabled || !summary || summary.balanceCents <= 0}
                onClick={() => openModal({ kind: "wallet-withdraw" })}
                className="rounded-xl border border-slate-600 px-3.5 py-2 text-xs font-extrabold text-slate-200 disabled:opacity-50"
              >
                Sacar
              </button>
            </div>
          </div>
          <div className="rounded-2xl border border-slate-700 bg-[#162033] p-5 text-right">
            <span className="text-[11px] font-bold text-slate-400">VALOR DO INVENTÁRIO</span>
            <b className="font-mono-num block text-3xl font-extrabold text-white">
              {summary ? formatBrl(summary.inventoryValueCents) : "…"}
            </b>
            <span className="block text-[11px] text-slate-400">
              {summary ? `${summary.inventoryItemCount} ${summary.inventoryItemCount === 1 ? "item" : "itens"} · pela cotação` : ""}
            </span>
          </div>
        </div>
      </section>

      {loadError && (
        <p className="rounded-xl border border-rose-800 bg-rose-950/50 px-4 py-3 text-xs text-rose-300">{loadError}</p>
      )}

      <div className="flex flex-wrap gap-2 text-xs font-bold">
        {tabs.map((t) => (
          <button
            key={t.id}
            type="button"
            onClick={() => setTab(t.id)}
            className={`rounded-xl px-4 py-2.5 ${
              tab === t.id
                ? "border border-sky-400/50 bg-[#162033] text-sky-400"
                : "border border-slate-800 bg-[#111827] text-slate-400"
            }`}
          >
            {t.label}
          </button>
        ))}
      </div>

      {tab === "market" && (
        <div className="space-y-6">
          <section className="space-y-3">
            <h2 className="font-display text-lg font-extrabold text-white">Itens da loja</h2>
            {items.length === 0 && <p className="text-xs text-slate-400">Nenhum item disponível no momento.</p>}
            <div className="grid gap-4 md:grid-cols-2">
              {items.map((item) => {
                const key = `store:${item.slug}`;
                return (
                  <div key={item.slug} className="flex gap-4 rounded-2xl border border-slate-800 bg-[#111827] p-5">
                    <ItemThumb imageUrl={item.imageUrl} name={item.name} />
                    <div className="min-w-0 flex-1 space-y-1">
                      <div className="flex flex-wrap items-center gap-2">
                        <b className="font-display text-base text-white">{item.name}</b>
                        <span className="rounded-full bg-[#162033] px-2.5 py-0.5 text-[10px] font-bold text-sky-300">
                          {item.rarity}
                        </span>
                      </div>
                      <p className="text-xs text-slate-400">
                        {item.gameTitle}
                        {item.ownedCount > 0 && <> · Você possui: <b>{item.ownedCount}</b></>}
                      </p>
                      <div className="flex flex-wrap items-center gap-2 pt-1">
                        <span className="text-[11px] text-slate-500">Cotação</span>
                        <span className="font-mono-num text-sm font-extrabold text-white">
                          {formatBrl(item.currentPriceCents)}
                        </span>
                        {item.hasMarketQuote ? (
                          <ChangeBadge percent={item.change7dPercent} />
                        ) : (
                          <span className="text-[11px] text-slate-500">preço de lançamento · sem negociações ainda</span>
                        )}
                      </div>
                      <p className="text-[11px] text-slate-400">
                        {item.isSoldInStore
                          ? `Loja: ${formatBrl(item.referencePriceCents)}${
                              item.remainingInStore !== null ? ` · restam ${item.remainingInStore} de ${item.maxSupply}` : ""
                            }`
                          : "Esgotado na loja · disponível só entre jogadores"}
                        {item.lowestListingCents !== null &&
                          ` · ${item.activeListingCount} à venda a partir de ${formatBrl(item.lowestListingCents)}`}
                      </p>
                    </div>
                    <div className="flex shrink-0 flex-col gap-2 text-xs font-bold">
                      {item.isSoldInStore && (
                        <button
                          type="button"
                          disabled={busyKey !== null}
                          onClick={() => void buyFromStore(item)}
                          className="rounded-xl bg-orange-500 px-4 py-2 text-slate-950 hover:bg-orange-400 disabled:opacity-50"
                        >
                          {buttonLabel(key, "Comprar na loja", `Confirmar ${formatBrl(item.referencePriceCents)}`)}
                        </button>
                      )}
                      <button
                        type="button"
                        onClick={() => openModal({ kind: "item-history", slug: item.slug, name: item.name })}
                        className="rounded-xl border border-slate-700 bg-[#162033] px-4 py-2 text-sky-300"
                      >
                        Histórico
                      </button>
                    </div>
                  </div>
                );
              })}
            </div>
          </section>

          <section className="space-y-3">
            <h2 className="font-display text-lg font-extrabold text-white">Anúncios de jogadores</h2>
            {listings.length === 0 && (
              <p className="text-xs text-slate-400">Nenhum item anunciado agora. Anuncie os seus pela aba Meu inventário.</p>
            )}
            <div className="grid gap-4 md:grid-cols-2">
              {listings.map((listing) => {
                const key = listing.isOwnListing ? `cancel:${listing.listingId}` : `listing:${listing.listingId}`;
                return (
                  <div key={listing.listingId} className="flex gap-4 rounded-2xl border border-slate-800 bg-[#111827] p-5">
                    <ItemThumb imageUrl={listing.imageUrl} name={listing.itemName} />
                    <div className="min-w-0 flex-1 space-y-1">
                      <b className="font-display text-base text-white">{listing.itemName}</b>
                      <p className="text-xs text-slate-400">
                        {listing.gameTitle} · vendido por {listing.isOwnListing ? "você" : listing.sellerName}
                      </p>
                      <p className="flex flex-wrap items-baseline gap-2 pt-1">
                        <span className="font-mono-num text-sm font-extrabold text-white">{formatBrl(listing.priceCents)}</span>
                        <span className="text-[11px] text-slate-500">cotação {formatBrl(listing.currentPriceCents)}</span>
                      </p>
                    </div>
                    <div className="shrink-0 text-xs font-bold">
                      {listing.isOwnListing ? (
                        <button
                          type="button"
                          disabled={busyKey !== null}
                          onClick={() => void cancelListing(listing.listingId)}
                          className="rounded-xl border border-slate-700 bg-[#162033] px-4 py-2 text-slate-300 disabled:opacity-50"
                        >
                          {buttonLabel(key, "Cancelar", "Confirmar")}
                        </button>
                      ) : (
                        <button
                          type="button"
                          disabled={busyKey !== null}
                          onClick={() => void buyListing(listing)}
                          className="rounded-xl bg-orange-500 px-4 py-2 text-slate-950 hover:bg-orange-400 disabled:opacity-50"
                        >
                          {buttonLabel(key, "Comprar", `Confirmar ${formatBrl(listing.priceCents)}`)}
                        </button>
                      )}
                    </div>
                  </div>
                );
              })}
            </div>
          </section>
        </div>
      )}

      {tab === "inventory" && (
        <section className="space-y-3">
          <p className="text-xs text-slate-400">
            Valor total pela cotação:{" "}
            <b className="font-mono-num text-white">{inventory ? formatBrl(inventory.totalValueCents) : "…"}</b>
          </p>
          {inventory?.items.length === 0 && (
            <p className="text-xs text-slate-400">Seu inventário está vazio. Compre itens na aba Mercado.</p>
          )}
          <div className="grid gap-4 md:grid-cols-2">
            {inventory?.items.map((copy) => {
              const listed = copy.status === "Listed" && copy.activeListingId;
              return (
                <div key={copy.inventoryItemId} className="flex gap-4 rounded-2xl border border-slate-800 bg-[#111827] p-5">
                  <ItemThumb imageUrl={copy.imageUrl} name={copy.itemName} />
                  <div className="min-w-0 flex-1 space-y-1">
                    <div className="flex flex-wrap items-center gap-2">
                      <b className="font-display text-base text-white">{copy.itemName}</b>
                      <span className="rounded-full bg-[#162033] px-2.5 py-0.5 text-[10px] font-bold text-sky-300">{copy.rarity}</span>
                    </div>
                    <p className="text-xs text-slate-400">{copy.gameTitle}</p>
                    <div className="flex flex-wrap items-center gap-2 pt-1">
                      <span className="text-[11px] text-slate-500">Cotação</span>
                      <span className="font-mono-num text-sm font-extrabold text-white">{formatBrl(copy.currentValueCents)}</span>
                      <ChangeBadge percent={copy.change7dPercent} />
                    </div>
                    <p className="text-[11px] text-slate-500">
                      Você pagou {formatBrl(copy.acquiredPriceCents)} em {new Date(copy.acquiredAtUtc).toLocaleDateString("pt-BR")}
                    </p>
                    {listed && copy.listingPriceCents !== null && (
                      <p className="text-[11px] font-bold text-amber-300">Anunciado por {formatBrl(copy.listingPriceCents)}</p>
                    )}
                  </div>
                  <div className="flex shrink-0 flex-col gap-2 text-xs font-bold">
                    {listed ? (
                      <button
                        type="button"
                        disabled={busyKey !== null}
                        onClick={() => void cancelListing(copy.activeListingId!)}
                        className="rounded-xl border border-slate-700 bg-[#162033] px-4 py-2 text-slate-300 disabled:opacity-50"
                      >
                        {buttonLabel(`cancel:${copy.activeListingId}`, "Cancelar anúncio", "Confirmar")}
                      </button>
                    ) : (
                      copy.isTradable && (
                        <button
                          type="button"
                          onClick={() =>
                            openModal({
                              kind: "sell-item",
                              item: {
                                id: copy.inventoryItemId,
                                name: copy.itemName,
                                gameTitle: copy.gameTitle,
                                priceCents: copy.currentValueCents,
                              },
                            })
                          }
                          className="rounded-xl bg-orange-500 px-4 py-2 text-slate-950 hover:bg-orange-400"
                        >
                          Vender
                        </button>
                      )
                    )}
                    <button
                      type="button"
                      onClick={() => openModal({ kind: "item-history", slug: copy.itemSlug, name: copy.itemName })}
                      className="rounded-xl border border-slate-700 bg-[#162033] px-4 py-2 text-sky-300"
                    >
                      Histórico
                    </button>
                  </div>
                </div>
              );
            })}
          </div>
        </section>
      )}

      {tab === "statement" && (
        <section className="overflow-x-auto rounded-2xl border border-slate-800 bg-[#111827]">
          {transactions.length === 0 ? (
            <p className="p-6 text-xs text-slate-400">Nenhuma movimentação ainda. Adicione saldo via Pix para começar.</p>
          ) : (
            <table className="w-full min-w-[560px] text-xs">
              <thead>
                <tr className="text-left text-[11px] text-slate-500">
                  <th className="px-5 py-3 font-semibold">Data</th>
                  <th className="px-5 py-3 font-semibold">Movimento</th>
                  <th className="px-5 py-3 text-right font-semibold">Valor</th>
                  <th className="px-5 py-3 text-right font-semibold">Saldo</th>
                </tr>
              </thead>
              <tbody>
                {transactions.map((transaction) => (
                  <tr key={transaction.transactionId} className="border-t border-slate-800">
                    <td className="px-5 py-3 text-slate-400">{new Date(transaction.createdAtUtc).toLocaleString("pt-BR")}</td>
                    <td className="px-5 py-3">
                      <b className="block text-slate-100">{transactionTypeLabels[transaction.type]}</b>
                      <span className="text-slate-400">{transaction.description}</span>
                      {transaction.feeCents > 0 && (
                        <span className="block text-[11px] text-slate-500">Taxa da plataforma: {formatBrl(transaction.feeCents)}</span>
                      )}
                    </td>
                    <td
                      className={`px-5 py-3 text-right font-mono-num font-bold ${
                        transaction.amountCents >= 0 ? "text-emerald-400" : "text-slate-100"
                      }`}
                    >
                      {formatSignedBrl(transaction.amountCents)}
                    </td>
                    <td className="px-5 py-3 text-right font-mono-num text-slate-300">{formatBrl(transaction.balanceAfterCents)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
          {hasMoreTransactions && (
            <div className="border-t border-slate-800 p-3 text-center">
              <button type="button" onClick={() => void loadMoreTransactions()} className="text-xs font-bold text-sky-300">
                Carregar mais
              </button>
            </div>
          )}
        </section>
      )}

      {tab === "withdrawals" && (
        <section className="space-y-3">
          {limits?.withdrawalsRequireApproval && (
            <p className="text-xs text-slate-400">
              Os saques passam por uma aprovação da equipe antes do envio do Pix. Se não forem aprovados, o valor volta
              para a sua carteira.
            </p>
          )}
          {withdrawals.length === 0 ? (
            <p className="text-xs text-slate-400">Nenhum saque solicitado.</p>
          ) : (
            <div className="divide-y divide-slate-800 rounded-2xl border border-slate-800 bg-[#111827]">
              {withdrawals.map((withdrawal) => (
                <div key={withdrawal.withdrawalId} className="flex flex-wrap items-center justify-between gap-3 p-5 text-xs">
                  <div>
                    <b className="font-mono-num text-sm text-white">{formatBrl(withdrawal.amountCents)}</b>
                    <span className="block text-slate-400">
                      {withdrawal.pixKeyType} {withdrawal.pixKeyMasked} · {new Date(withdrawal.createdAtUtc).toLocaleString("pt-BR")}
                    </span>
                    {withdrawal.failureReason && <span className="block text-rose-300">{withdrawal.failureReason}</span>}
                  </div>
                  <span className="rounded-full border border-slate-700 bg-[#162033] px-3 py-1 text-[11px] font-bold text-slate-200">
                    {withdrawalStatusLabels[withdrawal.status]}
                  </span>
                </div>
              ))}
            </div>
          )}
        </section>
      )}
    </div>
  );
}
