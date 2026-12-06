"use client";

import Image from "next/image";
import Link from "next/link";
import { useEffect, useState, type FormEvent } from "react";
import { AchievementsPanel } from "@/components/achievements-panel";
import { usePlatform } from "@/components/platform-provider";
import {
  apiFetch,
  BANNER_THEMES,
  getBannerThemeClass,
  resolveAvatarPath,
} from "@/lib/platform-api";
import type {
  FriendRequestPolicy,
  Inventory,
  PlatformAchievementItem,
  ProfileVisibilityScope,
} from "@/lib/platform-types";
import { formatPriceCents } from "@/lib/store-catalog";

type ProfileTab = "overview" | "achievements" | "data" | "wishlist" | "wallet";

export default function ProfilePage() {
  const {
    user,
    profile,
    loadingAuth,
    wishlist,
    friends,
    openModal,
    refreshSession,
    toggleWishlist,
    pushToast,
  } = usePlatform();

  const [tab, setTab] = useState<ProfileTab>("overview");
  const [achievements, setAchievements] = useState<PlatformAchievementItem[]>([]);

  useEffect(() => {
    if (!user) return;
    let active = true;
    void apiFetch<PlatformAchievementItem[]>("/api/platform/platform-achievements")
      .then((res) => {
        if (active) setAchievements(res);
      })
      .catch(() => {
        if (active) setAchievements([]);
      });
    return () => {
      active = false;
    };
  }, [user]);

  const effectiveAchievements = user ? achievements : [];

  // Real inventory (same source as /carteira); only loaded when the wallet tab is opened.
  const [inventory, setInventory] = useState<Inventory | null>(null);
  useEffect(() => {
    if (!user || tab !== "wallet") return;
    let active = true;
    void apiFetch<Inventory>("/api/platform/inventory")
      .then((res) => {
        if (active) setInventory(res);
      })
      .catch(() => {
        if (active) setInventory({ totalValueCents: 0, itemCount: 0, items: [] });
      });
    return () => {
      active = false;
    };
  }, [user, tab]);
  const sellableItems = (inventory?.items ?? []).filter((item) => item.status === "Owned" && item.isTradable);

  if (loadingAuth) {
    return <div className="py-12 text-sm text-slate-400">Carregando perfil…</div>;
  }

  if (!user || !profile) {
    return (
      <div className="mx-auto max-w-xl rounded-3xl border border-slate-800 bg-[#111827] p-8 text-center">
        <h1 className="font-display text-2xl font-extrabold text-white">
          Entre para acessar seu Perfil
        </h1>
        <p className="mt-2 text-sm text-slate-400">
          Gerencie seu avatar, conquistas da plataforma, sessões ativas e controles de privacidade.
        </p>
        <div className="mt-6 flex justify-center gap-3">
          <Link
            href="/entrar"
            className="rounded-xl bg-orange-500 px-6 py-2.5 text-sm font-extrabold text-slate-950"
          >
            Entrar
          </Link>
          <Link
            href="/criar-conta"
            className="rounded-xl border border-slate-700 px-6 py-2.5 text-sm font-bold text-slate-200"
          >
            Criar Conta
          </Link>
        </div>
      </div>
    );
  }

  const unlockedCount = effectiveAchievements.filter((a) => a.completedAtUtc).length;

  return (
    <div className="space-y-6">
      {/* CAPA UNIFICADA DO PERFIL */}
      <section
        className={`rounded-3xl border border-slate-800 bg-gradient-to-r ${getBannerThemeClass(profile.bannerThemeId)} p-6 md:p-8`}
      >
        <div className="flex flex-wrap items-center justify-between gap-6">
          <div className="flex items-center gap-5">
            <button
              type="button"
              onClick={() => openModal({ kind: "avatar" })}
              title="Alterar Avatar"
              className="group relative shrink-0 overflow-hidden rounded-2xl border-2 border-sky-400 bg-[#0A0E17] p-1"
            >
              <Image
                src={resolveAvatarPath(profile.profileIconId)}
                alt={profile.playerName ?? "Avatar"}
                width={76}
                height={76}
                className="rounded-xl"
              />
              <span className="absolute inset-x-0 bottom-0 bg-black/75 py-0.5 text-center text-[10px] font-bold text-sky-300 opacity-0 transition group-hover:opacity-100">
                Trocar
              </span>
            </button>
            <div className="space-y-1">
              <div className="flex flex-wrap items-center gap-2.5">
                <h1 className="font-display text-3xl font-extrabold text-white">
                  {profile.playerName ?? "Sem Gamertag"}
                </h1>
                <span className="rounded-full bg-[#0A0E17]/80 px-3 py-0.5 font-mono-num text-xs font-extrabold text-amber-300 border border-amber-500/40">
                  NÍVEL {profile.platformLevel} · {profile.platformExperience} XP
                </span>
              </div>
              <p className="max-w-xl text-xs text-slate-200">
                {profile.bio || "Adicione uma biografia curta na aba Dados do Usuário."}
              </p>
              <div className="flex flex-wrap gap-3 pt-1 text-[11px] font-semibold text-slate-300">
                <span>● Online</span>
                <span>{friends.length} amigos</span>
                <span>{unlockedCount} conquistas ON FIRE</span>
              </div>
            </div>
          </div>

          <div className="flex flex-wrap gap-2">
            {profile.playerName && (
              <Link
                href={`/u/${encodeURIComponent(profile.playerName)}`}
                className="rounded-xl border border-slate-600 bg-[#0A0E17]/80 px-4 py-2 text-xs font-bold text-sky-300 hover:border-sky-400"
              >
                Ver Perfil Público ↗
              </Link>
            )}
            <button
              type="button"
              onClick={() => openModal({ kind: "avatar" })}
              className="rounded-xl bg-orange-500 px-4 py-2 text-xs font-extrabold text-slate-950"
            >
              Editar Avatar &amp; Nome
            </button>
          </div>
        </div>
      </section>

      {/* BARRA DE ABAS COESA DENTRO DO PERFIL */}
      <div className="flex flex-wrap gap-2 border-b border-slate-800 pb-3 text-xs font-bold">
        {(
          [
            { id: "overview", label: "Visão Geral" },
            { id: "achievements", label: "Conquistas" },
            { id: "data", label: "Dados do Usuário & Segurança" },
            { id: "wishlist", label: `Lista de Desejos (${wishlist.length})` },
            { id: "wallet", label: "Carteira & Mercado" },
          ] as const
        ).map((item) => (
          <button
            key={item.id}
            type="button"
            onClick={() => setTab(item.id)}
            className={`rounded-xl px-4 py-2.5 transition ${
              tab === item.id
                ? "bg-[#162033] text-sky-400 border border-sky-400/50"
                : "text-slate-400 hover:bg-[#111827] hover:text-white"
            }`}
          >
            {item.label}
          </button>
        ))}
      </div>

      {/* ABA 1: VISÃO GERAL & CONQUISTAS DA PLATAFORMA */}
      {tab === "overview" && (
        <div className="grid gap-6 lg:grid-cols-[1.5fr_1fr]">
          <section className="space-y-3 rounded-2xl border border-slate-800 bg-[#111827] p-6">
            <h2 className="font-display text-xl font-extrabold text-white">
              Conquistas da Plataforma ON FIRE
            </h2>
            {effectiveAchievements.length === 0 ? (
              <p className="text-xs text-slate-400">
                Nenhuma conquista carregada (aplique a migration no banco para exibir os marcos).
              </p>
            ) : (
              <div className="space-y-3">
                {effectiveAchievements.map((ach) => {
                  const unlocked = Boolean(ach.completedAtUtc);
                  return (
                    <div
                      key={ach.code}
                      className={`flex items-center justify-between gap-4 rounded-xl border p-4 ${
                        unlocked
                          ? "border-emerald-500/40 bg-emerald-950/20"
                          : "border-slate-800 bg-[#162033]"
                      }`}
                    >
                      <div>
                        <b className="text-sm text-white">{ach.name}</b>
                        <p className="text-xs text-slate-400">{ach.description}</p>
                      </div>
                      <div className="text-right">
                        <span
                          className={`font-mono-num text-xs font-extrabold ${
                            unlocked ? "text-emerald-400" : "text-amber-300"
                          }`}
                        >
                          +{ach.points} XP
                        </span>
                        <span className="block text-[10px] text-slate-400">
                          {unlocked
                            ? "Desbloqueada ✓"
                            : `${ach.progressCurrent} / ${ach.targetProgress}`}
                        </span>
                      </div>
                    </div>
                  );
                })}
              </div>
            )}
          </section>

          <aside className="space-y-4">
            <div className="rounded-2xl border border-slate-800 bg-[#111827] p-6 space-y-3">
              <h3 className="font-display text-lg font-extrabold text-white">Atalhos Rápidos</h3>
              <button
                type="button"
                onClick={() => openModal({ kind: "change-password" })}
                className="w-full rounded-xl border border-slate-700 bg-[#162033] px-4 py-2.5 text-left text-xs font-bold text-slate-200 hover:border-sky-400"
              >
                Alterar Senha de Acesso →
              </button>
              <button
                type="button"
                onClick={() => openModal({ kind: "sessions" })}
                className="w-full rounded-xl border border-slate-700 bg-[#162033] px-4 py-2.5 text-left text-xs font-bold text-slate-200 hover:border-sky-400"
              >
                Gerenciar Dispositivos &amp; Sessões →
              </button>
              <button
                type="button"
                onClick={() => openModal({ kind: "two-factor" })}
                className="w-full rounded-xl border border-slate-700 bg-[#162033] px-4 py-2.5 text-left text-xs font-bold text-slate-200 hover:border-sky-400"
              >
                Autenticação em 2 Etapas (2FA) →
              </button>
            </div>
          </aside>
        </div>
      )}

      {/* ABA: CONQUISTAS (PLATAFORMA + JOGOS) */}
      {tab === "achievements" && <AchievementsPanel />}

      {/* ABA 2: DADOS DO USUÁRIO, PRIVACIDADE & SEGURANÇA */}
      {tab === "data" && (
        <div className="grid gap-6 lg:grid-cols-[1.4fr_1fr]">
          <ProfileDataForm
            key={`${profile.userId}-${profile.bannerThemeId}-${profile.bio ?? ""}-${profile.profileVisibility}-${profile.libraryVisibility}-${profile.friendRequestPolicy}-${profile.preferredLanguage}`}
            email={user.email}
            playerName={profile.playerName}
            profileIconId={profile.profileIconId || 1}
            initialBio={profile.bio ?? ""}
            initialBannerThemeId={profile.bannerThemeId || 1}
            initialProfileVisibility={profile.profileVisibility}
            initialLibraryVisibility={profile.libraryVisibility}
            initialInventoryVisibility={profile.inventoryVisibility}
            initialFriendRequestPolicy={profile.friendRequestPolicy}
            initialPreferredLanguage={profile.preferredLanguage || "pt-BR"}
            onRequireGamertag={() => openModal({ kind: "avatar" })}
            onSaved={async () => {
              await refreshSession();
              pushToast({ title: "Dados do perfil atualizados!", tone: "success" });
            }}
            onError={(msg) => pushToast({ title: "Erro ao salvar alterações", body: msg, tone: "error" })}
          />

          <aside className="space-y-4">
            <div className="space-y-3 rounded-2xl border border-slate-800 bg-[#111827] p-6">
              <h3 className="font-display text-lg font-extrabold text-white">Segurança &amp; LGPD</h3>
              <button
                type="button"
                onClick={() => openModal({ kind: "change-password" })}
                className="w-full rounded-xl border border-slate-700 bg-[#162033] py-2.5 text-xs font-bold text-sky-300"
              >
                Alterar Senha Logado
              </button>
              <button
                type="button"
                onClick={() => openModal({ kind: "sessions" })}
                className="w-full rounded-xl border border-slate-700 bg-[#162033] py-2.5 text-xs font-bold text-slate-200"
              >
                Sessões Ativas &amp; Dispositivos
              </button>
              <button
                type="button"
                onClick={() => openModal({ kind: "two-factor" })}
                className="w-full rounded-xl border border-slate-700 bg-[#162033] py-2.5 text-xs font-bold text-slate-200"
              >
                Autenticação em 2 Etapas (2FA)
              </button>
              <hr className="border-slate-800" />
              <button
                type="button"
                onClick={() => openModal({ kind: "deactivate-account" })}
                className="w-full rounded-xl border border-rose-800/80 bg-rose-950/30 py-2.5 text-xs font-bold text-rose-300 hover:bg-rose-950/60"
              >
                Desativar / Excluir Conta (LGPD)
              </button>
            </div>
          </aside>
        </div>
      )}

      {/* ABA 3: WISHLIST */}
      {tab === "wishlist" && (
        <div className="rounded-2xl border border-slate-800 bg-[#111827] p-6">
          <h2 className="font-display mb-4 text-xl font-extrabold text-white">
            Sua Lista de Desejos ({wishlist.length})
          </h2>
          {wishlist.length === 0 ? (
            <p className="text-xs text-slate-400">Nenhum jogo salvo na Lista de Desejos.</p>
          ) : (
            <div className="space-y-3">
              {wishlist.map((item) => (
                <div
                  key={item.slug}
                  className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-slate-800 bg-[#162033] p-4"
                >
                  <div>
                    <Link
                      href={`/jogos/${encodeURIComponent(item.slug)}`}
                      className="font-display text-base font-extrabold text-white hover:text-sky-300"
                    >
                      {item.title}
                    </Link>
                    <p className="text-xs text-slate-400">{item.tagline}</p>
                  </div>
                  <div className="flex items-center gap-3">
                    <span className="font-mono-num text-sm font-bold text-white">
                      {formatPriceCents(item.priceCents, item.discountPercent)}
                    </span>
                    <button
                      type="button"
                      onClick={() => void toggleWishlist({ slug: item.slug, title: item.title }, true)}
                      className="rounded-lg border border-slate-700 px-3 py-1.5 text-xs text-rose-300"
                    >
                      Remover
                    </button>
                  </div>
                </div>
              ))}
            </div>
          )}
        </div>
      )}

      {/* ABA 4: CARTEIRA & MERCADO */}
      {tab === "wallet" && (
        <div className="space-y-4 rounded-2xl border border-slate-800 bg-[#111827] p-6">
          <div className="flex flex-wrap items-center justify-between gap-3">
            <div>
              <span className="rounded-full border border-emerald-700 bg-emerald-950 px-2.5 py-0.5 text-[10px] font-extrabold text-emerald-300">
                ECONOMIA &amp; PAGAMENTOS · PIX
              </span>
              <h2 className="font-display mt-1 text-xl font-extrabold text-white">
                Carteira &amp; Itens em Valorização
              </h2>
            </div>
            <Link
              href="/carteira"
              className="rounded-xl bg-orange-500 px-4 py-2 text-xs font-extrabold text-slate-950"
            >
              Abrir Tela Completa da Carteira →
            </Link>
          </div>
          {inventory === null ? (
            <p className="text-xs text-slate-400">Carregando inventário…</p>
          ) : sellableItems.length === 0 ? (
            <p className="rounded-xl border border-dashed border-slate-700 p-4 text-xs text-slate-400">
              Você ainda não tem itens para vender. Compre itens na loja ou no mercado da{" "}
              <Link href="/carteira" className="font-bold text-sky-400">
                Carteira
              </Link>
              .
            </p>
          ) : (
          <div className="grid gap-3 md:grid-cols-2">
            {sellableItems.slice(0, 4).map((item) => (
              <div
                key={item.inventoryItemId}
                className="flex items-center justify-between rounded-xl border border-slate-800 bg-[#162033] p-4 text-xs"
              >
                <div>
                  <b className="text-sm text-white">{item.itemName}</b>
                  <p className="text-slate-400">
                    {item.gameTitle} · Valor atual: {formatPriceCents(item.currentValueCents)}
                  </p>
                </div>
                <button
                  type="button"
                  onClick={() =>
                    openModal({
                      kind: "sell-item",
                      item: {
                        id: item.inventoryItemId,
                        name: item.itemName,
                        gameTitle: item.gameTitle,
                        priceCents: item.currentValueCents,
                      },
                    })
                  }
                  className="rounded-lg bg-sky-400 px-3 py-1.5 font-extrabold text-slate-950"
                >
                  Vender Item
                </button>
              </div>
            ))}
          </div>
          )}
        </div>
      )}
    </div>
  );
}

function ProfileDataForm({
  email,
  playerName,
  profileIconId,
  initialBio,
  initialBannerThemeId,
  initialProfileVisibility,
  initialLibraryVisibility,
  initialInventoryVisibility,
  initialFriendRequestPolicy,
  initialPreferredLanguage,
  onRequireGamertag,
  onSaved,
  onError,
}: {
  email: string;
  playerName: string | null;
  profileIconId: number;
  initialBio: string;
  initialBannerThemeId: number;
  initialProfileVisibility: ProfileVisibilityScope;
  initialLibraryVisibility: ProfileVisibilityScope;
  initialInventoryVisibility: ProfileVisibilityScope;
  initialFriendRequestPolicy: FriendRequestPolicy;
  initialPreferredLanguage: string;
  onRequireGamertag: () => void;
  onSaved: () => Promise<void>;
  onError: (msg: string) => void;
}) {
  const [bio, setBio] = useState(initialBio);
  const [bannerThemeId, setBannerThemeId] = useState(initialBannerThemeId);
  const [profileVisibility, setProfileVisibility] = useState(initialProfileVisibility);
  const [libraryVisibility, setLibraryVisibility] = useState(initialLibraryVisibility);
  const [friendRequestPolicy, setFriendRequestPolicy] = useState(initialFriendRequestPolicy);
  const [preferredLanguage, setPreferredLanguage] = useState(initialPreferredLanguage);
  const [saving, setSaving] = useState(false);

  async function handleSubmit(e: FormEvent) {
    e.preventDefault();
    if (!playerName) {
      onRequireGamertag();
      return;
    }
    setSaving(true);
    try {
      await apiFetch("/api/platform/profile", {
        method: "PUT",
        body: JSON.stringify({
          playerName,
          profileIconId,
          bio,
          bannerThemeId,
          profileVisibility,
          libraryVisibility,
          inventoryVisibility: initialInventoryVisibility,
          friendRequestPolicy,
          preferredLanguage,
        }),
      });
      await onSaved();
    } catch (err) {
      onError(err instanceof Error ? err.message : "Erro ao salvar.");
    } finally {
      setSaving(false);
    }
  }

  return (
    <form
      onSubmit={handleSubmit}
      className="space-y-4 rounded-2xl border border-slate-800 bg-[#111827] p-6"
    >
      <h2 className="font-display text-xl font-extrabold text-white">
        Dados Pessoais &amp; Controles de Privacidade
      </h2>
      <div className="flex justify-between rounded-xl border border-slate-800 bg-[#162033] px-4 py-3 text-xs">
        <span className="text-slate-400">E-mail cadastrado</span>
        <b className="text-white">{email}</b>
      </div>
      <div>
        <label className="mb-1 block text-xs font-semibold text-slate-300">
          Biografia Curta (até 280 caracteres)
        </label>
        <textarea
          maxLength={280}
          rows={3}
          value={bio}
          onChange={(e) => setBio(e.target.value)}
          placeholder="Conte o que você curte jogar na ON FIRE…"
          className="w-full rounded-xl border border-slate-700 bg-[#162033] px-3.5 py-2.5 text-xs text-white outline-none focus:border-sky-400"
        />
      </div>

      <div>
        <label className="mb-2 block text-xs font-semibold text-slate-300">
          Tema de Capa do Perfil
        </label>
        <div className="grid grid-cols-3 gap-2">
          {BANNER_THEMES.map((theme) => (
            <button
              key={theme.id}
              type="button"
              onClick={() => setBannerThemeId(theme.id)}
              className={`rounded-xl border bg-gradient-to-r p-2.5 text-left text-[11px] font-bold ${theme.css} ${
                bannerThemeId === theme.id ? "border-orange-500 ring-1 ring-orange-500" : "border-slate-700"
              }`}
            >
              {theme.name}
            </button>
          ))}
        </div>
      </div>

      <div className="grid gap-3 md:grid-cols-2">
        <div>
          <label className="mb-1 block text-xs text-slate-300">Visibilidade do Perfil</label>
          <select
            value={profileVisibility}
            onChange={(e) => setProfileVisibility(e.target.value as ProfileVisibilityScope)}
            className="w-full rounded-xl border border-slate-700 bg-[#162033] px-3 py-2 text-xs text-white"
          >
            <option value="Public">Público</option>
            <option value="FriendsOnly">Apenas Amigos</option>
            <option value="Private">Privado</option>
          </select>
        </div>
        <div>
          <label className="mb-1 block text-xs text-slate-300">Biblioteca &amp; Tempo de Jogo</label>
          <select
            value={libraryVisibility}
            onChange={(e) => setLibraryVisibility(e.target.value as ProfileVisibilityScope)}
            className="w-full rounded-xl border border-slate-700 bg-[#162033] px-3 py-2 text-xs text-white"
          >
            <option value="Public">Público</option>
            <option value="FriendsOnly">Apenas Amigos</option>
            <option value="Private">Privado</option>
          </select>
        </div>
        <div>
          <label className="mb-1 block text-xs text-slate-300">Pedidos de Amizade</label>
          <select
            value={friendRequestPolicy}
            onChange={(e) => setFriendRequestPolicy(e.target.value as FriendRequestPolicy)}
            className="w-full rounded-xl border border-slate-700 bg-[#162033] px-3 py-2 text-xs text-white"
          >
            <option value="Everyone">Todos os Jogadores</option>
            <option value="Nobody">Ninguém</option>
          </select>
        </div>
        <div>
          <label className="mb-1 block text-xs text-slate-300">Idioma Preferido</label>
          <select
            value={preferredLanguage}
            onChange={(e) => setPreferredLanguage(e.target.value)}
            className="w-full rounded-xl border border-slate-700 bg-[#162033] px-3 py-2 text-xs text-white"
          >
            <option value="pt-BR">Português (Brasil)</option>
            <option value="en-US">English</option>
            <option value="es-ES">Español</option>
          </select>
        </div>
      </div>

      <button
        type="submit"
        disabled={saving}
        className="rounded-xl bg-orange-500 px-6 py-2.5 text-xs font-extrabold text-slate-950 hover:bg-orange-400"
      >
        {saving ? "Salvando…" : "Salvar Alterações do Perfil"}
      </button>
    </form>
  );
}
