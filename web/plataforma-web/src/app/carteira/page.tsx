"use client";

import { useCallback, useEffect, useMemo, useState } from "react";
import { usePlatform } from "@/components/platform-provider";
import { apiFetch } from "@/lib/platform-api";
import type {
  BulkMarketPurchaseResult,
  GameItem,
  Inventory,
  InventoryItem,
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

const tabFromParam: Record<string, WalletTab> = {
  mercado: "market",
  inventario: "inventory",
  extrato: "statement",
  saques: "withdrawals",
};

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

const MAX_CHIP_QUANTITY = 500;

/** Chips of one denomination held by the player (one inventory row per chip). */
interface ChipGroup {
  itemSlug: string;
  itemName: string;
  imageUrl: string | null;
  gameTitle: string;
  faceValue: number;
  currentValueCents: number;
  change7dPercent: number;
  free: InventoryItem[];
  listed: InventoryItem[];
  inPlay: number;
}

/** Player listings of one chip denomination (cheapest first). */
interface ChipListingGroup {
  itemSlug: string;
  itemName: string;
  imageUrl: string | null;
  gameTitle: string;
  currentPriceCents: number;
  prices: number[];
}

interface OwnChipListingGroup {
  itemSlug: string;
  itemName: string;
  imageUrl: string | null;
  gameTitle: string;
  listingIds: string[];
  minCents: number;
  maxCents: number;
}

function ownChipListingsSummary(own: MarketListing[]): OwnChipListingGroup[] {
  const groups = new Map<string, OwnChipListingGroup>();
  for (const listing of own) {
    let group = groups.get(listing.itemSlug);
    if (!group) {
      group = {
        itemSlug: listing.itemSlug,
        itemName: listing.itemName,
        imageUrl: listing.imageUrl,
        gameTitle: listing.gameTitle,
        listingIds: [],
        minCents: listing.priceCents,
        maxCents: listing.priceCents,
      };
      groups.set(listing.itemSlug, group);
    }
    group.listingIds.push(listing.listingId);
    group.minCents = Math.min(group.minCents, listing.priceCents);
    group.maxCents = Math.max(group.maxCents, listing.priceCents);
  }
  return [...groups.values()];
}

function clampQuantity(text: string | undefined, max: number) {
  const value = Math.floor(Number(text ?? "1") || 0);
  return Math.min(Math.max(value, 1), Math.max(1, max));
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
  const [quantities, setQuantities] = useState<Record<string, string>>({});

  const chipSlugs = useMemo(() => {
    const slugs = new Set<string>();
    for (const item of items) if (item.kind === "Chip") slugs.add(item.slug);
    for (const copy of inventory?.items ?? []) if (copy.kind === "Chip") slugs.add(copy.itemSlug);
    return slugs;
  }, [items, inventory]);

  const chipGroups = useMemo(() => {
    const groups = new Map<string, ChipGroup>();
    for (const copy of inventory?.items ?? []) {
      if (copy.kind !== "Chip") continue;
      let group = groups.get(copy.itemSlug);
      if (!group) {
        group = {
          itemSlug: copy.itemSlug,
          itemName: copy.itemName,
          imageUrl: copy.imageUrl,
          gameTitle: copy.gameTitle,
          faceValue: copy.faceValue ?? 0,
          currentValueCents: copy.currentValueCents,
          change7dPercent: copy.change7dPercent,
          free: [],
          listed: [],
          inPlay: 0,
        };
        groups.set(copy.itemSlug, group);
      }
      if (copy.status === "InPlay") group.inPlay++;
      else if (copy.status === "Listed") group.listed.push(copy);
      else group.free.push(copy);
    }
    return [...groups.values()].sort((a, b) => a.faceValue - b.faceValue);
  }, [inventory]);

  const otherInventory = useMemo(() => (inventory?.items ?? []).filter((copy) => copy.kind !== "Chip"), [inventory]);

  const chipListingGroups = useMemo(() => {
    const groups = new Map<string, ChipListingGroup>();
    for (const listing of listings) {
      if (listing.isOwnListing || !chipSlugs.has(listing.itemSlug)) continue;
      let group = groups.get(listing.itemSlug);
      if (!group) {
        group = {
          itemSlug: listing.itemSlug,
          itemName: listing.itemName,
          imageUrl: listing.imageUrl,
          gameTitle: listing.gameTitle,
          currentPriceCents: listing.currentPriceCents,
          prices: [],
        };
        groups.set(listing.itemSlug, group);
      }
      group.prices.push(listing.priceCents);
    }
    for (const group of groups.values()) group.prices.sort((a, b) => a - b);
    return [...groups.values()];
  }, [listings, chipSlugs]);

  const ownChipListings = useMemo(
    () => listings.filter((listing) => listing.isOwnListing && chipSlugs.has(listing.itemSlug)),
    [listings, chipSlugs],
  );
  const otherListings = useMemo(() => listings.filter((listing) => !chipSlugs.has(listing.itemSlug)), [listings, chipSlugs]);

  function quantityInput(key: string, max: number) {
    return (
      <label className="flex items-center gap-1.5 text-[11px] text-slate-400">
        Qtd.
        <input
          inputMode="numeric"
          value={quantities[key] ?? "1"}
          onChange={(event) => {
            setConfirmKey(null);
            setQuantities((current) => ({ ...current, [key]: event.target.value.replace(/\D/g, "").slice(0, 3) }));
          }}
          onBlur={() => setQuantities((current) => ({ ...current, [key]: String(clampQuantity(current[key], max)) }))}
          className="w-14 rounded-lg border border-slate-700 bg-[#0f1625] px-2 py-1.5 text-center font-mono-num text-xs text-white"
        />
      </label>
    );
  }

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

  // Deep links from the launcher: ?aba=mercado|inventario|extrato|saques and ?acao=depositar (opens the Pix top-up).
  useEffect(() => {
    const params = new URLSearchParams(window.location.search);
    const linkedTab = tabFromParam[params.get("aba") ?? ""];
    if (linkedTab) {
      const timer = window.setTimeout(() => setTab(linkedTab), 0);
      return () => window.clearTimeout(timer);
    }
  }, []);

  const [depositLinkHandled, setDepositLinkHandled] = useState(false);
  const pixAvailable = summary?.limits.pixAvailable;
  useEffect(() => {
    if (depositLinkHandled || pixAvailable === undefined) return;
    const timer = window.setTimeout(() => {
      setDepositLinkHandled(true);
      if (new URLSearchParams(window.location.search).get("acao") === "depositar" && pixAvailable) {
        openModal({ kind: "wallet-deposit" });
      }
    }, 0);
    return () => window.clearTimeout(timer);
  }, [depositLinkHandled, pixAvailable, openModal]);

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

  const buyFromStore = (item: GameItem, quantity = 1) =>
    confirmThen(`store:${item.slug}`, async () => {
      const query = item.kind === "Chip" ? `?quantity=${quantity}` : "";
      const result = await apiFetch<WalletPurchaseResult>(
        `/api/platform/items/${encodeURIComponent(item.slug)}/purchase${query}`,
        // One key per confirmed purchase: a repeated request (double submit, retry) returns this same purchase.
        { method: "POST", headers: { "Idempotency-Key": crypto.randomUUID() } },
      );
      pushToast({
        title: item.kind === "Chip" ? "Fichas compradas" : item.kind === "Character" ? "Personagem desbloqueado" : item.kind === "Victory" ? "Vitória desbloqueada" : item.kind === "Outfit" ? "Roupa desbloqueada" : item.kind === "TableAnimation" ? "Animação de mesa desbloqueada" : "Item comprado",
        body:
          item.kind === "Chip"
            ? `${result.quantity ?? quantity} × ${item.name} no seu inventário. Saldo: ${formatBrl(result.balanceCents)}.`
            : item.kind === "Character"
              ? `${item.name} já está liberado no Poker Party: escolha no seu perfil (a roupa vem junto). Saldo: ${formatBrl(result.balanceCents)}.`
              : item.kind === "Victory"
                ? `${item.name} já está liberada no Poker Party: escolha na aba Vitória do perfil. Saldo: ${formatBrl(result.balanceCents)}.`
                : item.kind === "Outfit"
                  ? `${item.name} já está liberada no Poker Party: vista na aba Roupas do perfil. Saldo: ${formatBrl(result.balanceCents)}.`
                  : item.kind === "TableAnimation"
                    ? `${item.name} já está liberada no Poker Party: escolha na aba Animações da mesa do perfil. Saldo: ${formatBrl(result.balanceCents)}.`
                    : `${item.name} está no seu inventário. Saldo: ${formatBrl(result.balanceCents)}.`,
        tone: "success",
      });
    });

  const buyCheapestChips = (group: ChipListingGroup, quantity: number) =>
    confirmThen(`chips:${group.itemSlug}`, async () => {
      const take = Math.min(quantity, group.prices.length);
      const result = await apiFetch<BulkMarketPurchaseResult>("/api/platform/market/listings/buy-cheapest", {
        method: "POST",
        body: JSON.stringify({
          itemSlug: group.itemSlug,
          quantity: take,
          maxUnitPriceCents: group.prices[take - 1],
        }),
      });
      pushToast({
        title: "Compra concluída",
        body: `${result.bought} × ${group.itemName} por ${formatBrl(result.spentCents)}. Saldo: ${formatBrl(result.balanceCents)}.`,
        tone: "success",
      });
    });

  const cancelListings = (key: string, listingIds: string[], label: string) =>
    confirmThen(key, async () => {
      for (const listingId of listingIds) {
        await apiFetch<MarketListing>(`/api/platform/market/listings/${encodeURIComponent(listingId)}`, {
          method: "DELETE",
        });
      }
      pushToast({ title: "Anúncios cancelados", body: `${listingIds.length} × ${label} voltaram para o seu inventário.`, tone: "info" });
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
                const isChip = item.kind === "Chip";
                const isCharacter = item.kind === "Character";
                const isVictory = item.kind === "Victory";
                const isOutfit = item.kind === "Outfit";
                const isTableAnim = item.kind === "TableAnimation";
                const alreadyOwned = (isCharacter || isVictory || isOutfit || isTableAnim) && item.ownedCount > 0;
                const storeQuantity = isChip ? clampQuantity(quantities[key], MAX_CHIP_QUANTITY) : 1;
                return (
                  <div key={item.slug} className="flex gap-4 rounded-2xl border border-slate-800 bg-[#111827] p-5">
                    <ItemThumb imageUrl={item.imageUrl} name={item.name} />
                    <div className="min-w-0 flex-1 space-y-1">
                      <div className="flex flex-wrap items-center gap-2">
                        <b className="font-display text-base text-white">{item.name}</b>
                        <span className="rounded-full bg-[#162033] px-2.5 py-0.5 text-[10px] font-bold text-sky-300">
                          {item.rarity}
                        </span>
                        {isCharacter && (
                          <span className="rounded-full bg-violet-500/15 px-2.5 py-0.5 text-[10px] font-bold text-violet-300">
                            Personagem · vem com a roupa
                          </span>
                        )}
                        {isVictory && (
                          <span className="rounded-full bg-amber-500/15 px-2.5 py-0.5 text-[10px] font-bold text-amber-300">
                            Animação de vitória
                          </span>
                        )}
                        {isTableAnim && (
                          <span className="rounded-full bg-sky-500/15 px-2.5 py-0.5 text-[10px] font-bold text-sky-300">
                            Animação de mesa
                          </span>
                        )}
                        {isOutfit && (
                          <span className="rounded-full bg-pink-500/15 px-2.5 py-0.5 text-[10px] font-bold text-pink-300">
                            Roupa · serve em vários personagens
                          </span>
                        )}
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
                      {item.isSoldInStore && isChip && quantityInput(key, MAX_CHIP_QUANTITY)}
                      {alreadyOwned && (
                        <span className="rounded-xl border border-emerald-700/60 bg-emerald-500/10 px-4 py-2 text-center text-emerald-300">
                          Você já tem
                        </span>
                      )}
                      {item.isSoldInStore && !alreadyOwned && (
                        <button
                          type="button"
                          disabled={busyKey !== null}
                          onClick={() => void buyFromStore(item, storeQuantity)}
                          className="rounded-xl bg-orange-500 px-4 py-2 text-slate-950 hover:bg-orange-400 disabled:opacity-50"
                        >
                          {buttonLabel(
                            key,
                            isChip ? `Comprar ${storeQuantity}` : "Comprar na loja",
                            `Confirmar ${formatBrl(item.referencePriceCents * storeQuantity)}`,
                          )}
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
              {chipListingGroups.map((group) => {
                const key = `chips:${group.itemSlug}`;
                const take = clampQuantity(quantities[key], Math.min(group.prices.length, MAX_CHIP_QUANTITY));
                const total = group.prices.slice(0, take).reduce((sum, price) => sum + price, 0);
                return (
                  <div key={key} className="flex gap-4 rounded-2xl border border-slate-800 bg-[#111827] p-5">
                    <ItemThumb imageUrl={group.imageUrl} name={group.itemName} />
                    <div className="min-w-0 flex-1 space-y-1">
                      <b className="font-display text-base text-white">{group.itemName}</b>
                      <p className="text-xs text-slate-400">
                        {group.gameTitle} · {group.prices.length} à venda por jogadores
                      </p>
                      <p className="flex flex-wrap items-baseline gap-2 pt-1">
                        <span className="text-[11px] text-slate-500">a partir de</span>
                        <span className="font-mono-num text-sm font-extrabold text-white">{formatBrl(group.prices[0])}</span>
                        <span className="text-[11px] text-slate-500">cotação {formatBrl(group.currentPriceCents)}</span>
                      </p>
                    </div>
                    <div className="flex shrink-0 flex-col gap-2 text-xs font-bold">
                      {quantityInput(key, Math.min(group.prices.length, MAX_CHIP_QUANTITY))}
                      <button
                        type="button"
                        disabled={busyKey !== null}
                        onClick={() => void buyCheapestChips(group, take)}
                        className="rounded-xl bg-orange-500 px-4 py-2 text-slate-950 hover:bg-orange-400 disabled:opacity-50"
                      >
                        {buttonLabel(key, `Comprar ${take}`, `Confirmar ${formatBrl(total)}`)}
                      </button>
                    </div>
                  </div>
                );
              })}
              {ownChipListingsSummary(ownChipListings).map((group) => {
                const key = `cancel-chips:${group.itemSlug}`;
                return (
                  <div key={key} className="flex gap-4 rounded-2xl border border-slate-800 bg-[#111827] p-5">
                    <ItemThumb imageUrl={group.imageUrl} name={group.itemName} />
                    <div className="min-w-0 flex-1 space-y-1">
                      <b className="font-display text-base text-white">{group.itemName}</b>
                      <p className="text-xs text-slate-400">
                        {group.gameTitle} · você anunciou {group.listingIds.length}
                      </p>
                      <p className="font-mono-num pt-1 text-sm font-extrabold text-white">
                        {group.minCents === group.maxCents
                          ? `${formatBrl(group.minCents)} cada`
                          : `${formatBrl(group.minCents)} a ${formatBrl(group.maxCents)}`}
                      </p>
                    </div>
                    <div className="shrink-0 text-xs font-bold">
                      <button
                        type="button"
                        disabled={busyKey !== null}
                        onClick={() => void cancelListings(key, group.listingIds, group.itemName)}
                        className="rounded-xl border border-slate-700 bg-[#162033] px-4 py-2 text-slate-300 disabled:opacity-50"
                      >
                        {buttonLabel(key, "Cancelar todos", "Confirmar")}
                      </button>
                    </div>
                  </div>
                );
              })}
              {otherListings.map((listing) => {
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
            {chipGroups.map((group) => {
              const total = group.free.length + group.listed.length + group.inPlay;
              const cancelKey = `cancel-chips:${group.itemSlug}`;
              return (
                <div key={group.itemSlug} className="flex gap-4 rounded-2xl border border-slate-800 bg-[#111827] p-5">
                  <ItemThumb imageUrl={group.imageUrl} name={group.itemName} />
                  <div className="min-w-0 flex-1 space-y-1">
                    <div className="flex flex-wrap items-center gap-2">
                      <b className="font-display text-base text-white">
                        {group.itemName} <span className="font-mono-num text-sky-300">× {total}</span>
                      </b>
                      <span className="rounded-full bg-[#162033] px-2.5 py-0.5 text-[10px] font-bold text-sky-300">Ficha</span>
                    </div>
                    <p className="text-xs text-slate-400">
                      {group.gameTitle} · {group.faceValue * total} em fichas
                    </p>
                    <div className="flex flex-wrap items-center gap-2 pt-1">
                      <span className="text-[11px] text-slate-500">Cotação</span>
                      <span className="font-mono-num text-sm font-extrabold text-white">{formatBrl(group.currentValueCents)}</span>
                      <span className="text-[11px] text-slate-500">cada · total {formatBrl(group.currentValueCents * total)}</span>
                      <ChangeBadge percent={group.change7dPercent} />
                    </div>
                    <p className="flex flex-wrap gap-x-3 text-[11px]">
                      <span className="text-slate-300">{group.free.length} livres</span>
                      {group.inPlay > 0 && <span className="font-bold text-emerald-300">{group.inPlay} na mesa</span>}
                      {group.listed.length > 0 && <span className="font-bold text-amber-300">{group.listed.length} anunciadas</span>}
                    </p>
                  </div>
                  <div className="flex shrink-0 flex-col gap-2 text-xs font-bold">
                    {group.free.length > 0 && group.free[0].isTradable && (
                      <button
                        type="button"
                        onClick={() =>
                          openModal({
                            kind: "sell-item",
                            item: {
                              id: group.free[0].inventoryItemId,
                              name: group.itemName,
                              gameTitle: group.gameTitle,
                              priceCents: group.currentValueCents,
                              bulk: { itemSlug: group.itemSlug, maxQuantity: Math.min(group.free.length, MAX_CHIP_QUANTITY) },
                            },
                          })
                        }
                        className="rounded-xl bg-orange-500 px-4 py-2 text-slate-950 hover:bg-orange-400"
                      >
                        Pôr no mercado
                      </button>
                    )}
                    {group.listed.length > 0 && (
                      <button
                        type="button"
                        disabled={busyKey !== null}
                        onClick={() =>
                          void cancelListings(
                            cancelKey,
                            group.listed.map((copy) => copy.activeListingId).filter((id): id is string => !!id),
                            group.itemName,
                          )
                        }
                        className="rounded-xl border border-slate-700 bg-[#162033] px-4 py-2 text-slate-300 disabled:opacity-50"
                      >
                        {buttonLabel(cancelKey, "Cancelar anúncios", "Confirmar")}
                      </button>
                    )}
                    <button
                      type="button"
                      onClick={() => openModal({ kind: "item-history", slug: group.itemSlug, name: group.itemName })}
                      className="rounded-xl border border-slate-700 bg-[#162033] px-4 py-2 text-sky-300"
                    >
                      Histórico
                    </button>
                  </div>
                </div>
              );
            })}
            {otherInventory.map((copy) => {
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
