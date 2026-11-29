"use client";

import { useState } from "react";
import { usePlatform } from "@/components/platform-provider";
import { formatPriceCents, marketPreviewItems } from "@/lib/store-catalog";

type WalletTab = "market" | "inventory" | "history";

export default function WalletMarketPage() {
  const { openModal, pushToast } = usePlatform();
  const [tab, setTab] = useState<WalletTab>("market");

  return (
    <div className="space-y-6">
      <section className="flex flex-wrap items-center justify-between gap-4 rounded-3xl border border-amber-700/50 bg-[#111827] p-6 md:p-8">
        <div className="space-y-2">
          <span className="rounded-full border border-amber-600 bg-amber-950/60 px-3 py-1 text-[10px] font-extrabold text-amber-300">
            FASE 2 · ECONOMIA &amp; API DE PAGAMENTOS (UI PRONTA)
          </span>
          <h1 className="font-display text-3xl font-extrabold text-white">
            Carteira &amp; Mercado de Itens
          </h1>
          <p className="max-w-2xl text-xs text-slate-300">
            Acompanhe a valorização dos seus itens obtidos nos jogos e escolha quando anunciar no
            mercado ou usar seu saldo na loja.
          </p>
        </div>

        <div className="rounded-2xl border border-slate-700 bg-[#162033] p-5 text-right">
          <span className="text-[11px] font-bold text-slate-400">SALDO NA CARTEIRA</span>
          <b className="font-mono-num block text-3xl font-extrabold text-emerald-400">
            R$ 145,00
          </b>
          <div className="mt-3 flex gap-2">
            <button
              type="button"
              onClick={() =>
                pushToast({
                  title: "Adicionar Fundos via Pix (Fase 2)",
                  body: "A tela e fluxo estão prontos para conectar ao gateway de pagamentos na Fase 2.",
                  tone: "info",
                })
              }
              className="rounded-xl bg-sky-400 px-3.5 py-2 text-xs font-extrabold text-slate-950"
            >
              + Adicionar Fundos (Pix)
            </button>
          </div>
        </div>
      </section>

      <div className="flex flex-wrap gap-2 text-xs font-bold">
        {(
          [
            { id: "market", label: "Mercado & Valorização de Itens" },
            { id: "inventory", label: "Meu Inventário (Itens para Vender)" },
            { id: "history", label: "Extrato da Carteira" },
          ] as const
        ).map((t) => (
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

      {tab === "history" ? (
        <div className="rounded-2xl border border-slate-800 bg-[#111827] p-6 text-xs text-slate-300">
          O extrato detalhado de depósitos, vendas de itens e compras será alimentado pela API
          financeira na Fase 2.
        </div>
      ) : (
        <div className="grid gap-4 md:grid-cols-2">
          {marketPreviewItems
            .filter((item) => (tab === "inventory" ? item.ownedCount > 0 : true))
            .map((item) => (
              <div
                key={item.id}
                className="flex items-center justify-between gap-4 rounded-2xl border border-slate-800 bg-[#111827] p-5"
              >
                <div className="space-y-1">
                  <div className="flex items-center gap-2">
                    <b className="font-display text-lg text-white">{item.name}</b>
                    <span className="rounded-full bg-[#162033] px-2.5 py-0.5 text-[10px] font-bold text-sky-300">
                      {item.rarity}
                    </span>
                  </div>
                  <p className="text-xs text-slate-400">
                    {item.gameTitle} · Você possui: <b>{item.ownedCount}</b>
                  </p>
                  <div className="flex items-center gap-2 pt-1 text-xs">
                    <span className="font-mono-num font-extrabold text-white">
                      {formatPriceCents(item.priceCents)}
                    </span>
                    <span
                      className={`font-mono-num font-bold ${
                        item.change7dPercent >= 0 ? "text-emerald-400" : "text-rose-400"
                      }`}
                    >
                      {item.change7dPercent >= 0 ? "+" : ""}
                      {item.change7dPercent}% (7d)
                    </span>
                  </div>
                </div>

                <div className="flex flex-col gap-2 text-xs font-bold">
                  {item.ownedCount > 0 && (
                    <button
                      type="button"
                      onClick={() =>
                        openModal({
                          kind: "sell-item",
                          item: {
                            id: item.id,
                            name: item.name,
                            gameTitle: item.gameTitle,
                            priceCents: item.priceCents,
                          },
                        })
                      }
                      className="rounded-xl bg-orange-500 px-4 py-2 text-slate-950 hover:bg-orange-400"
                    >
                      Vender Item
                    </button>
                  )}
                  <button
                    type="button"
                    onClick={() =>
                      pushToast({
                        title: "Compra de Item no Mercado (Fase 2)",
                        body: "Disponível assim que a Carteira transacional for ativada.",
                        tone: "info",
                      })
                    }
                    className="rounded-xl border border-slate-700 bg-[#162033] px-4 py-2 text-sky-300"
                  >
                    Comprar
                  </button>
                </div>
              </div>
            ))}
        </div>
      )}
    </div>
  );
}
