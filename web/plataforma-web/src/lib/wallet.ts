import type {
  WalletDepositStatus,
  WalletTransactionType,
  WalletWithdrawalStatus,
} from "@/lib/platform-types";

/** Fired after any action that changes balance, inventory or listings, so open wallet views reload. */
export const WALLET_CHANGED_EVENT = "platform:wallet-changed";

export function notifyWalletChanged(): void {
  if (typeof window !== "undefined") {
    window.dispatchEvent(new Event(WALLET_CHANGED_EVENT));
  }
}

const brl = new Intl.NumberFormat("pt-BR", { style: "currency", currency: "BRL" });

/** Formats cents as reais, including zero and negative values (e.g. statement debits). */
export function formatBrl(cents: number): string {
  return brl.format(cents / 100);
}

/** Formats a signed statement amount: "+ R$ 50,00" / "− R$ 12,90". */
export function formatSignedBrl(cents: number): string {
  return `${cents >= 0 ? "+" : "−"} ${brl.format(Math.abs(cents) / 100)}`;
}

/** Parses a value typed in reais ("12,90", "12.90", "R$ 12") into cents, or null when invalid. */
export function parseBrlToCents(input: string): number | null {
  const cleaned = input.replace(/[R$\s]/g, "").replace(/\.(?=\d{3}(\D|$))/g, "").replace(",", ".");
  if (!/^\d+(\.\d{1,2})?$/.test(cleaned)) {
    return null;
  }
  return Math.round(Number(cleaned) * 100);
}

export const priceReasonLabels: Record<string, string> = {
  Initial: "Lançamento",
  AdminUpdate: "Ajuste do preço de lançamento",
  MarketSale: "Venda entre jogadores",
};

export function formatChangePercent(percent: number): string {
  const rounded = Math.round(percent * 10) / 10;
  return `${rounded > 0 ? "+" : ""}${rounded.toLocaleString("pt-BR")}%`;
}

export const transactionTypeLabels: Record<WalletTransactionType, string> = {
  Deposit: "Recarga",
  Withdrawal: "Saque",
  WithdrawalReversal: "Saque devolvido",
  GamePurchase: "Compra de jogo",
  ItemPurchase: "Compra de item",
  MarketPurchase: "Compra no mercado",
  MarketSale: "Venda no mercado",
  DepositRefund: "Recarga reembolsada",
  Adjustment: "Ajuste",
};

export const depositStatusLabels: Record<WalletDepositStatus, string> = {
  Pending: "Aguardando pagamento",
  Completed: "Confirmada",
  Expired: "Expirada",
  Failed: "Falhou",
  Refunded: "Reembolsada",
  RequiresReview: "Em verificação",
};

export const withdrawalStatusLabels: Record<WalletWithdrawalStatus, string> = {
  PendingApproval: "Aguardando aprovação",
  Processing: "Em processamento",
  Completed: "Concluído",
  Failed: "Não concluído",
  Rejected: "Não aprovado",
  RequiresReview: "Em verificação",
};
