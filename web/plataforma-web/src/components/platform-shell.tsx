"use client";

import Image from "next/image";
import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { useEffect, useState, type FormEvent, type ReactNode } from "react";
import { OnFireWordmark } from "@/components/onfire-wordmark";
import { PlatformDrawers } from "@/components/platform-drawers";
import { PlatformModals } from "@/components/platform-modals";
import { usePlatform } from "@/components/platform-provider";
import { apiFetch, resolveAvatarPath } from "@/lib/platform-api";
import type { WalletSummary } from "@/lib/platform-types";
import { formatBrl, WALLET_CHANGED_EVENT } from "@/lib/wallet";

const TOAST_TONES = {
  info: { box: "border-sky-500/40 bg-[#0F2236]", title: "text-sky-300", icon: "i", iconBox: "bg-sky-400/15 text-sky-300" },
  success: { box: "border-emerald-500/40 bg-[#0E2420]", title: "text-emerald-300", icon: "✓", iconBox: "bg-emerald-400/15 text-emerald-300" },
  warning: { box: "border-amber-500/40 bg-[#2A2110]", title: "text-amber-300", icon: "!", iconBox: "bg-amber-400/15 text-amber-300" },
  error: { box: "border-rose-500/40 bg-[#2A1218]", title: "text-rose-300", icon: "✕", iconBox: "bg-rose-400/15 text-rose-300" },
} as const;

const PUBLIC_AUTH_ROUTES = [
  "/entrar",
  "/criar-conta",
  "/recuperar-senha",
  "/redefinir-senha",
  "/legal",
];

function isPublicAuthRoute(pathname: string): boolean {
  return PUBLIC_AUTH_ROUTES.some(
    (route) => pathname === route || pathname.startsWith(`${route}/`),
  );
}

export function PlatformShell({ children }: { children: ReactNode }) {
  const pathname = usePathname();
  const router = useRouter();
  const {
    user,
    profile,
    loadingAuth,
    apiOnline,
    notifications,
    unreadChatCount,
    cart,
    activeDrawer,
    modal,
    toasts,
    dismissToast,
    setActiveDrawer,
    openModal,
    logout,
  } = usePlatform();

  const [searchInput, setSearchInput] = useState("");
  const [avatarMenuOpen, setAvatarMenuOpen] = useState(false);
  const [cookiesAccepted, setCookiesAccepted] = useState(true);
  const [walletBalanceCents, setWalletBalanceCents] = useState<number | null>(null);

  // Wallet balance chip in the topbar; reloads whenever any screen changes the wallet.
  useEffect(() => {
    if (!user) return;
    let active = true;
    const load = () =>
      apiFetch<WalletSummary>("/api/platform/wallet")
        .then((summary) => {
          if (active) setWalletBalanceCents(summary.balanceCents);
        })
        .catch(() => {
          // The chip simply hides when the wallet is unavailable.
        });
    const initial = window.setTimeout(() => void load(), 0);
    const onChanged = () => void load();
    window.addEventListener(WALLET_CHANGED_EVENT, onChanged);
    return () => {
      active = false;
      window.clearTimeout(initial);
      window.removeEventListener(WALLET_CHANGED_EVENT, onChanged);
    };
  }, [user]);

  const isPublicRoute = isPublicAuthRoute(pathname);
  const requiresAuthRedirect = !isPublicRoute && !loadingAuth && !user;

  useEffect(() => {
    if (requiresAuthRedirect) {
      const target =
        pathname && pathname !== "/"
          ? `/entrar?next=${encodeURIComponent(pathname)}`
          : "/entrar";
      router.replace(target);
    }
  }, [pathname, requiresAuthRedirect, router]);

  useEffect(() => {
    let active = true;
    void Promise.resolve().then(() => {
      if (!active) return;
      try {
        const saved = window.localStorage.getItem("onfire_cookies_ok");
        if (!saved) setCookiesAccepted(false);
      } catch {
        // Ignore storage error cleanly.
      }
    });
    return () => {
      active = false;
    };
  }, []);

  function acceptCookies() {
    setCookiesAccepted(true);
    try {
      window.localStorage.setItem("onfire_cookies_ok", "1");
    } catch {
      // Ignore storage error cleanly.
    }
  }

  function handleSearchSubmit(e: FormEvent) {
    e.preventDefault();
    const q = searchInput.trim();
    router.push(q ? `/loja?q=${encodeURIComponent(q)}` : "/loja");
  }

  const navItems = [
    { href: "/", label: "Loja", active: pathname === "/" || pathname.startsWith("/loja") || pathname.startsWith("/jogos") || pathname.startsWith("/produtoras") },
    { href: "/biblioteca", label: "Biblioteca", active: pathname.startsWith("/biblioteca") },
    { href: "/comunidade", label: "Comunidade", active: pathname.startsWith("/comunidade") || pathname.startsWith("/chat") },
    { href: "/carteira", label: "Carteira & Mercado", active: pathname.startsWith("/carteira") },
    { href: "/perfil", label: "Perfil", active: pathname.startsWith("/perfil") || pathname.startsWith("/u/") },
  ];

  return (
    <div className="flex min-h-screen flex-col bg-[#0A0E17] text-[#F8FAFC]">
      {/* TOPBAR UTILITÁRIA */}
      <header className="sticky top-0 z-40 border-b border-slate-800/80 bg-[#0A0E17]/95 backdrop-blur-md">
        <div className="mx-auto flex max-w-[1360px] flex-wrap items-center justify-between gap-3 px-4 py-3 md:px-6">
          <div className="flex items-center gap-6">
            <Link href={user ? "/" : "/entrar"} className="flex items-center gap-2.5">
              <Image
                src="/on-fire-logo-v1.svg"
                alt="ONFIRE"
                width={40}
                height={40}
                className="rounded-xl"
                priority
              />
              <OnFireWordmark />
            </Link>

            {user && (
              <nav className="hidden items-center gap-1 lg:flex">
                {navItems.map((item) => (
                  <Link
                    key={item.href}
                    href={item.href}
                    className={`rounded-lg px-3 py-2 text-xs font-bold transition ${
                      item.active
                        ? "bg-[#162033] text-sky-400"
                        : "text-slate-300 hover:bg-slate-800/70 hover:text-white"
                    }`}
                  >
                    {item.label}
                  </Link>
                ))}
              </nav>
            )}
          </div>

          {user && (
            <form
              onSubmit={handleSearchSubmit}
              className="hidden max-w-xs flex-1 items-center rounded-xl border border-slate-800 bg-[#111827] px-3 py-1.5 md:flex"
            >
              <input
                type="search"
                value={searchInput}
                onChange={(e) => setSearchInput(e.target.value)}
                placeholder="Buscar jogos na loja…"
                className="w-full bg-transparent text-xs text-slate-100 placeholder-slate-500 outline-none"
              />
              <button type="submit" className="text-xs font-bold text-sky-400">
                Buscar
              </button>
            </form>
          )}

          <div className="flex items-center gap-2">
            {user && (
              <>
                {walletBalanceCents !== null && (
                  <Link
                    href="/carteira"
                    title="Saldo da carteira"
                    className="hidden items-center gap-1.5 rounded-xl border border-slate-800 bg-[#111827] px-3 py-2 text-xs font-bold text-slate-100 hover:border-amber-400 sm:inline-flex"
                  >
                    <span aria-hidden>🪙</span>
                    <span className="font-mono-num">{formatBrl(walletBalanceCents)}</span>
                  </Link>
                )}

                <button
                  type="button"
                  onClick={() => setActiveDrawer("notifications")}
                  title="Notificações"
                  className="relative rounded-xl border border-slate-800 bg-[#111827] px-3 py-2 text-xs font-bold text-slate-200 hover:border-sky-400"
                >
                  🔔
                  {notifications.unreadCount > 0 && (
                    <span className="ml-1 rounded-full bg-orange-500 px-1.5 py-0.5 text-[10px] font-extrabold text-slate-950">
                      {notifications.unreadCount}
                    </span>
                  )}
                </button>

                <button
                  type="button"
                  onClick={() => setActiveDrawer("friends")}
                  title="Amigos & Chat 1:1"
                  className="relative rounded-xl border border-slate-800 bg-[#111827] px-3 py-2 text-xs font-bold text-slate-200 hover:border-sky-400"
                >
                  Amigos
                  {unreadChatCount > 0 && (
                    <span className="ml-1.5 rounded-full bg-sky-400 px-1.5 py-0.5 text-[10px] font-extrabold text-slate-950">
                      {unreadChatCount}
                    </span>
                  )}
                </button>

                <button
                  type="button"
                  onClick={() => openModal({ kind: "checkout" })}
                  title="Carrinho"
                  className="relative rounded-xl border border-slate-800 bg-[#111827] px-3 py-2 text-xs font-bold text-slate-200 hover:border-orange-500"
                >
                  🛒
                  {cart.length > 0 && (
                    <span className="ml-1 rounded-full bg-orange-500 px-1.5 py-0.5 text-[10px] font-extrabold text-slate-950">
                      {cart.length}
                    </span>
                  )}
                </button>
              </>
            )}

            {user ? (
              <div className="relative">
                <button
                  type="button"
                  onClick={() => setAvatarMenuOpen((cur) => !cur)}
                  className="flex items-center gap-2 rounded-xl border border-slate-700 bg-[#162033] px-2.5 py-1.5 text-xs font-bold hover:border-sky-400"
                >
                  <Image
                    src={resolveAvatarPath(profile?.profileIconId)}
                    alt="Avatar"
                    width={26}
                    height={26}
                    className="rounded-lg"
                  />
                  <span className="hidden max-w-[110px] truncate sm:inline">
                    {profile?.playerName ?? user.email}
                  </span>
                  <span className="text-slate-400">▾</span>
                </button>
                {avatarMenuOpen && (
                  <>
                    <div
                      className="fixed inset-0 z-40"
                      onClick={() => setAvatarMenuOpen(false)}
                      aria-hidden="true"
                    />
                    <div
                      onMouseLeave={() => setAvatarMenuOpen(false)}
                      className="absolute right-0 z-50 mt-2 w-56 rounded-xl border border-slate-700 bg-[#111827] p-2 text-xs shadow-2xl"
                    >
                    <div className="border-b border-slate-800 px-3 py-2">
                      <p className="font-bold text-white">
                        {profile?.playerName ?? "Configurar Gamertag"}
                      </p>
                      <span className="text-[11px] text-emerald-400">
                        ● Online · Nível {profile?.platformLevel ?? 1}
                      </span>
                    </div>
                    <Link
                      href="/perfil"
                      onClick={() => setAvatarMenuOpen(false)}
                      className="mt-1 block rounded-lg px-3 py-2 hover:bg-slate-800"
                    >
                      Minha Conta &amp; Perfil
                    </Link>
                    <Link
                      href="/biblioteca"
                      onClick={() => setAvatarMenuOpen(false)}
                      className="block rounded-lg px-3 py-2 hover:bg-slate-800"
                    >
                      Minha Biblioteca
                    </Link>
                    {(user.isStudioMember || user.isAdmin) && (
                      <Link
                        href="/painel-produtora"
                        onClick={() => setAvatarMenuOpen(false)}
                        className="block rounded-lg px-3 py-2 font-semibold text-orange-300 hover:bg-slate-800"
                      >
                        Painel da Produtora
                      </Link>
                    )}
                    <Link
                      href="/loja?wishlist=1"
                      onClick={() => setAvatarMenuOpen(false)}
                      className="block rounded-lg px-3 py-2 hover:bg-slate-800"
                    >
                      Lista de Desejos
                    </Link>
                    <button
                      type="button"
                      onClick={() => {
                        setAvatarMenuOpen(false);
                        openModal({ kind: "avatar" });
                      }}
                      className="block w-full rounded-lg px-3 py-2 text-left hover:bg-slate-800"
                    >
                      Alterar Avatar &amp; Gamertag
                    </button>
                    <button
                      type="button"
                      onClick={() => {
                        setAvatarMenuOpen(false);
                        void logout();
                      }}
                      className="mt-1 block w-full rounded-lg px-3 py-2 text-left font-bold text-rose-400 hover:bg-rose-950/40"
                    >
                      Sair da Conta
                    </button>
                    </div>
                  </>
                )}
              </div>
            ) : (
              <div className="flex items-center gap-1.5">
                <Link
                  href="/entrar"
                  className="rounded-xl border border-slate-700 px-3 py-2 text-xs font-bold text-slate-200 hover:border-sky-400"
                >
                  Entrar
                </Link>
                <Link
                  href="/criar-conta"
                  className="hidden rounded-xl bg-orange-500 px-3 py-2 text-xs font-extrabold text-slate-950 sm:inline-flex"
                >
                  Criar Conta
                </Link>
              </div>
            )}
          </div>
        </div>
      </header>

      {/* CONTEÚDO PRINCIPAL */}
      <main className="mx-auto w-full max-w-[1360px] flex-1 px-4 py-6 pb-24 md:px-6 md:pb-10">
        {!isPublicRoute && !user ? (
          <div className="mx-auto flex max-w-md flex-col items-center justify-center rounded-3xl border border-slate-800 bg-[#111827] p-8 text-center shadow-2xl">
            <Image
              src="/on-fire-logo-v1.svg"
              alt="ON FIRE"
              width={52}
              height={52}
              className="mb-4 rounded-xl"
            />
            <h2 className="font-display text-lg font-extrabold text-white">
              {loadingAuth ? "Verificando sua sessão…" : "Redirecionando para o login…"}
            </h2>
            <p className="mt-2 text-xs text-slate-400">
              Faça login com sua conta ON FIRE para acessar a plataforma.
            </p>
            {!loadingAuth && (
              <Link
                href="/entrar"
                className="mt-5 rounded-xl bg-orange-500 px-5 py-2.5 text-xs font-extrabold text-slate-950 hover:bg-orange-400"
              >
                Ir para Entrar
              </Link>
            )}
          </div>
        ) : (
          children
        )}
      </main>

      {/* RODAPÉ LEGAL & STATUS */}
      <footer className="hidden border-t border-slate-800/80 bg-[#070A11] py-6 text-xs text-slate-400 md:block">
        <div className="mx-auto flex max-w-[1360px] flex-wrap items-center justify-between gap-4 px-6">
          <div className="flex items-center gap-3">
            <OnFireWordmark size="sm" />
            <span
              className={`rounded-full px-2.5 py-0.5 text-[10px] font-bold ${
                apiOnline ? "bg-emerald-950 text-emerald-300" : "bg-amber-950 text-amber-300"
              }`}
            >
              {apiOnline ? "● Serviços Online" : "● Modo Demonstração Offline"}
            </span>
          </div>
          <div className="flex flex-wrap items-center gap-5">
            {user && (
              <>
                <Link href="/loja" className="hover:text-white">
                  Loja
                </Link>
                <Link href="/launcher" className="hover:text-white">
                  Baixar Launcher
                </Link>
                <Link href="/suporte" className="hover:text-white">
                  Suporte
                </Link>
              </>
            )}
            <Link href="/legal" className="hover:text-white">
              Termos de Uso &amp; Privacidade LGPD
            </Link>
          </div>
        </div>
      </footer>

      {/* BOTTOM NAVIGATION MOBILE */}
      {user && (
        <nav className="fixed inset-x-0 bottom-0 z-40 grid grid-cols-5 border-t border-slate-800 bg-[#0D1321]/95 pb-[max(0.5rem,env(safe-area-inset-bottom))] pt-2 text-center text-[10px] font-bold backdrop-blur-md md:hidden">
          {[
            { href: "/", icon: "⌂", label: "Loja", active: pathname === "/" || pathname.startsWith("/loja") || pathname.startsWith("/jogos") },
            { href: "/biblioteca", icon: "▦", label: "Biblioteca", active: pathname.startsWith("/biblioteca") },
            { href: "/chat", icon: "✉", label: "Chat", active: pathname.startsWith("/chat"), badge: unreadChatCount },
            { href: "/carteira", icon: "🪙", label: "Carteira", active: pathname.startsWith("/carteira") },
            { href: "/perfil", icon: "☺", label: "Perfil", active: pathname.startsWith("/perfil") },
          ].map((item) => (
            <Link
              key={item.href}
              href={item.href}
              className={`relative flex flex-col items-center gap-0.5 ${item.active ? "text-orange-400" : "text-slate-400"}`}
            >
              <span className="text-base leading-none" aria-hidden>
                {item.icon}
              </span>
              {item.label}
              {!!item.badge && (
                <span className="absolute right-[22%] top-[-4px] rounded-full bg-sky-400 px-1.5 text-[9px] font-extrabold text-slate-950">
                  {item.badge}
                </span>
              )}
            </Link>
          ))}
        </nav>
      )}

      {/* BANNER DE COOKIES */}
      {!cookiesAccepted && (
        <div className="fixed bottom-14 left-4 right-4 z-40 mx-auto flex max-w-3xl flex-wrap items-center justify-between gap-3 rounded-2xl border border-slate-700 bg-[#111827] px-4 py-3 text-xs shadow-2xl md:bottom-4">
          <p className="text-slate-300">
            Usamos cookies essenciais de sessão segura para manter seu login e preferência da loja.{" "}
            <Link href="/legal" className="font-semibold text-sky-400 underline">
              Saiba mais
            </Link>
            .
          </p>
          <button
            type="button"
            onClick={acceptCookies}
            className="rounded-xl bg-sky-400 px-4 py-1.5 text-xs font-extrabold text-slate-950"
          >
            Aceitar e Continuar
          </button>
        </div>
      )}

      {/* TOASTS RESPONSIVOS (DESLOCA PARA A ESQUERDA QUANDO HÁ MODAL LATERAL ATIVO) */}
      {toasts.length > 0 && (
        <div
          className={`fixed z-[70] flex flex-col gap-2 transition-all duration-200 ${
            activeDrawer !== "none"
              ? "top-16 left-3 right-3 w-auto md:top-auto md:left-auto md:bottom-5 md:right-[452px] md:w-80"
              : modal.kind !== "none"
                ? "bottom-16 right-4 w-80 md:bottom-5 md:right-6"
                : !cookiesAccepted
                  ? "bottom-28 right-4 w-80 md:bottom-20 md:right-5"
                  : "bottom-16 right-4 w-80 md:bottom-5 md:right-5"
          }`}
        >
          {toasts.map((toast) => {
            const tone = TOAST_TONES[toast.tone ?? "info"];
            return (
              <div
                key={toast.id}
                role={toast.tone === "error" ? "alert" : "status"}
                className={`flex gap-3 rounded-xl border p-3 text-xs text-slate-100 shadow-2xl ${tone.box}`}
              >
                <span
                  className={`flex h-6 w-6 shrink-0 items-center justify-center rounded-full text-[11px] font-extrabold ${tone.iconBox}`}
                  aria-hidden
                >
                  {tone.icon}
                </span>
                <div className="min-w-0 flex-1">
                  <div className="flex items-start justify-between gap-2">
                    <b className={tone.title}>{toast.title}</b>
                    <button
                      type="button"
                      onClick={() => dismissToast(toast.id)}
                      aria-label="Fechar aviso"
                      className="text-slate-400 hover:text-white"
                    >
                      ✕
                    </button>
                  </div>
                  {toast.body && <p className="mt-1 text-slate-300">{toast.body}</p>}
                  {toast.actionHref && (
                    <Link
                      href={toast.actionHref}
                      className="mt-2 inline-block font-bold text-orange-400 hover:underline"
                    >
                      {toast.actionLabel ?? "Abrir"} →
                    </Link>
                  )}
                </div>
              </div>
            );
          })}
        </div>
      )}

      <PlatformDrawers />
      <PlatformModals />
    </div>
  );
}
