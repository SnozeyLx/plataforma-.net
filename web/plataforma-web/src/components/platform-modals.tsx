"use client";

import Image from "next/image";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useState, type FormEvent } from "react";
import { usePlatform } from "@/components/platform-provider";
import {
  PASSWORD_REQUIREMENTS_HINT,
  validatePasswordComplexity,
} from "@/lib/password-policy";
import { apiFetch } from "@/lib/platform-api";
import { AVATAR_CATALOG, getAvatarDefinition } from "@/lib/avatar-catalog";
import type { SessionInfo } from "@/lib/platform-types";
import { formatPriceCents } from "@/lib/store-catalog";

export function PlatformModals() {
  const { modal } = usePlatform();

  const modalKey = `${modal.kind}-${modal.kind === "sell-item" ? modal.item.id : modal.kind === "confirm-remove-friend" ? modal.friend.userId : modal.kind === "confirm-block" ? modal.player.userId : ""}`;

  if (modal.kind === "none") return null;

  return <PlatformModalBody key={modalKey} />;
}

function PlatformModalBody() {
  const router = useRouter();
  const {
    profile,
    modal,
    cart,
    clearCart,
    closeModal,
    refreshSession,
    refreshSocialData,
    refreshNotifications,
    refreshWishlist,
    setActiveChatFriendId,
    logout,
    pushToast,
  } = usePlatform();

  // Avatar & Gamertag state
  const [playerNameDraft, setPlayerNameDraft] = useState(profile?.playerName ?? "");
  const [iconDraft, setIconDraft] = useState(profile?.profileIconId || 1);

  // Password change state
  const [currentPassword, setCurrentPassword] = useState("");
  const [newPassword, setNewPassword] = useState("");
  const [confirmPassword, setConfirmPassword] = useState("");
  const [revokeOthers, setRevokeOthers] = useState(true);

  // Sessions state
  const [sessions, setSessions] = useState<SessionInfo[]>([]);
  const [loadingSessions, setLoadingSessions] = useState(modal.kind === "sessions");

  // Deactivate state
  const [deactivatePassword, setDeactivatePassword] = useState("");

  // Sell item & Checkout state
  const [sellPriceBrl, setSellPriceBrl] = useState(
    modal.kind === "sell-item" ? (modal.item.priceCents / 100).toFixed(2) : "",
  );
  const [paymentMethod, setPaymentMethod] = useState<"pix" | "card" | "wallet">("pix");

  const [submitting, setSubmitting] = useState(false);
  const [errorMsg, setErrorMsg] = useState("");

  useEffect(() => {
    if (modal.kind === "sessions") {
      let active = true;
      void apiFetch<SessionInfo[]>("/api/platform/auth/sessions")
        .then((res) => {
          if (active) setSessions(res);
        })
        .catch((err) => {
          if (active) setErrorMsg(err instanceof Error ? err.message : "Erro ao carregar sessões.");
        })
        .finally(() => {
          if (active) setLoadingSessions(false);
        });
      return () => {
        active = false;
      };
    }
    return undefined;
  }, [modal.kind]);

  useEffect(() => {
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key === "Escape") closeModal();
    };
    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, [closeModal]);

  if (modal.kind === "none") return null;

  async function handleSaveAvatar(e: FormEvent) {
    e.preventDefault();
    if (!profile) return;
    const trimmed = playerNameDraft.trim();
    if (!/^[a-zA-Z0-9_]{3,24}$/.test(trimmed)) {
      setErrorMsg("Use de 3 a 24 letras, números ou underscores na Gamertag.");
      return;
    }

    setSubmitting(true);
    setErrorMsg("");
    try {
      await apiFetch("/api/platform/profile", {
        method: "PUT",
        body: JSON.stringify({
          playerName: trimmed,
          profileIconId: iconDraft,
          bio: profile.bio ?? "",
          bannerThemeId: profile.bannerThemeId ?? 1,
          profileVisibility: profile.profileVisibility,
          libraryVisibility: profile.libraryVisibility,
          inventoryVisibility: profile.inventoryVisibility,
          friendRequestPolicy: profile.friendRequestPolicy,
          preferredLanguage: profile.preferredLanguage,
        }),
      });
      await refreshSession();
      pushToast({ title: "Perfil atualizado", body: `${trimmed} salvo com sucesso.`, tone: "success" });
      closeModal();
    } catch (err) {
      setErrorMsg(err instanceof Error ? err.message : "Erro ao atualizar perfil.");
    } finally {
      setSubmitting(false);
    }
  }

  async function handleChangePassword(e: FormEvent) {
    e.preventDefault();
    const complexity = validatePasswordComplexity(newPassword);
    if (!complexity.isValid) {
      setErrorMsg(complexity.error ?? PASSWORD_REQUIREMENTS_HINT);
      return;
    }
    if (newPassword !== confirmPassword) {
      setErrorMsg("A confirmação da nova senha não coincide.");
      return;
    }

    setSubmitting(true);
    setErrorMsg("");
    try {
      await apiFetch("/api/platform/auth/password", {
        method: "PUT",
        body: JSON.stringify({
          currentPassword,
          newPassword,
          revokeOtherSessions: revokeOthers,
        }),
      });
      pushToast({
        title: "Senha atualizada",
        body: "Sua nova senha já está ativa.",
        tone: "success",
      });
      closeModal();
    } catch (err) {
      setErrorMsg(err instanceof Error ? err.message : "Não foi possível alterar a senha.");
    } finally {
      setSubmitting(false);
    }
  }

  async function handleRevokeSession(familyId: string) {
    setSubmitting(true);
    try {
      await apiFetch(`/api/platform/auth/sessions/${encodeURIComponent(familyId)}`, {
        method: "DELETE",
      });
      setSessions((cur) => cur.filter((s) => s.familyId !== familyId));
      pushToast({ title: "Sessão encerrada", tone: "info" });
    } catch (err) {
      setErrorMsg(err instanceof Error ? err.message : "Erro ao encerrar sessão.");
    } finally {
      setSubmitting(false);
    }
  }

  async function handleRevokeAllOtherSessions() {
    setSubmitting(true);
    try {
      await apiFetch("/api/platform/auth/sessions/others", { method: "DELETE" });
      const refreshed = await apiFetch<SessionInfo[]>("/api/platform/auth/sessions");
      setSessions(refreshed);
      pushToast({ title: "Outras sessões encerradas", tone: "success" });
    } catch (err) {
      setErrorMsg(err instanceof Error ? err.message : "Erro ao encerrar dispositivos.");
    } finally {
      setSubmitting(false);
    }
  }

  async function handleDeactivate(e: FormEvent) {
    e.preventDefault();
    setSubmitting(true);
    setErrorMsg("");
    try {
      await apiFetch("/api/platform/auth/account/deactivate", {
        method: "POST",
        body: JSON.stringify({ currentPassword: deactivatePassword }),
      });
      await logout();
    } catch (err) {
      setErrorMsg(err instanceof Error ? err.message : "Não foi possível desativar a conta.");
      setSubmitting(false);
    }
  }

  async function handleConfirmRemoveFriend(friendUserId: string, playerName: string) {
    setSubmitting(true);
    try {
      await apiFetch(`/api/platform/friends/${encodeURIComponent(friendUserId)}`, {
        method: "DELETE",
      });
      setActiveChatFriendId(null);
      await refreshSocialData();
      pushToast({ title: `${playerName} removido da sua lista de amigos`, tone: "info" });
      closeModal();
    } catch (err) {
      setErrorMsg(err instanceof Error ? err.message : "Erro ao remover amigo.");
    } finally {
      setSubmitting(false);
    }
  }

  async function handleConfirmBlock(userId: string, playerName: string) {
    setSubmitting(true);
    try {
      await apiFetch(`/api/platform/friends/blocks/${encodeURIComponent(userId)}`, {
        method: "PUT",
      });
      setActiveChatFriendId(null);
      await refreshSocialData();
      pushToast({ title: `${playerName} foi bloqueado`, tone: "warning" });
      closeModal();
    } catch (err) {
      setErrorMsg(err instanceof Error ? err.message : "Erro ao bloquear jogador.");
    } finally {
      setSubmitting(false);
    }
  }

  const cartTotalCents = cart.reduce((acc, item) => {
    const net =
      item.discountPercent > 0
        ? Math.round(item.priceCents * (1 - item.discountPercent / 100))
        : item.priceCents;
    return acc + net;
  }, 0);

  const selectedAvatar = getAvatarDefinition(iconDraft);

  return (
    <div className="fixed inset-0 z-[60] flex items-center justify-center bg-black/75 p-4 backdrop-blur-xs">
      <div
        className={`max-h-[92vh] w-full overflow-y-auto rounded-2xl border border-slate-700 bg-[#111827] p-6 text-slate-100 shadow-2xl ${
          modal.kind === "avatar" ? "max-w-xl" : "max-w-lg"
        }`}
      >
        {/* MODAL 1: AVATAR PICKER & GAMERTAG */}
        {modal.kind === "avatar" && (
          <form onSubmit={handleSaveAvatar} className="space-y-4">
            <div className="flex items-start justify-between">
              <div>
                <span className="text-[11px] font-bold tracking-wider text-sky-400">
                  PERFIL DO JOGADOR
                </span>
                <h3 className="font-display text-xl font-extrabold">Escolher Avatar &amp; Gamertag</h3>
              </div>
              <button type="button" onClick={closeModal} className="text-slate-400 hover:text-white">
                ✕
              </button>
            </div>
            <div className="flex items-center gap-3.5 rounded-xl border border-slate-800 bg-[#0A0E17]/70 p-3">
              <Image
                src={selectedAvatar.src}
                alt={selectedAvatar.name}
                width={56}
                height={56}
                className="rounded-xl border border-sky-400/60"
              />
              <div className="min-w-0 flex-1">
                <div className="flex items-center gap-2">
                  <span className="text-xs font-extrabold text-white">{selectedAvatar.name}</span>
                  <span className="font-mono-num text-[10px] font-bold text-slate-400">
                    #{String(selectedAvatar.id).padStart(2, "0")}
                  </span>
                </div>
                <p className="mt-0.5 text-[11px] text-slate-400">
                  Coleção Amigos Imaginários · WebP 512×512
                </p>
              </div>
              <div className="flex flex-col items-center gap-1 text-[10px] text-slate-400">
                <Image
                  src={selectedAvatar.src}
                  alt=""
                  width={28}
                  height={28}
                  className="rounded-full border border-slate-700"
                />
                <span>28px</span>
              </div>
            </div>
            <div>
              <label className="mb-1.5 block text-xs font-semibold text-slate-300">
                Gamertag (3–24 caracteres, letras, números ou _)
              </label>
              <input
                type="text"
                value={playerNameDraft}
                onChange={(e) => setPlayerNameDraft(e.target.value)}
                className="w-full rounded-xl border border-slate-700 bg-[#162033] px-3.5 py-2.5 text-sm text-white outline-none focus:border-sky-400"
              />
            </div>
            <div>
              <div className="mb-2 flex items-center justify-between">
                <label className="block text-xs font-semibold text-slate-300">
                  Ícone do Perfil (16 opções)
                </label>
                <span className="text-[11px] text-slate-400">
                  Selecionado: #{String(selectedAvatar.id).padStart(2, "0")} {selectedAvatar.name}
                </span>
              </div>
              <div className="grid grid-cols-4 gap-2.5">
                {AVATAR_CATALOG.map((avatar) => (
                  <button
                    key={avatar.id}
                    type="button"
                    onClick={() => setIconDraft(avatar.id)}
                    title={avatar.name}
                    className={`flex flex-col items-center gap-1 rounded-xl border p-2 transition ${
                      iconDraft === avatar.id
                        ? "border-orange-500 bg-orange-500/15 ring-1 ring-orange-500/60"
                        : "border-slate-700 bg-[#162033] hover:border-slate-500"
                    }`}
                  >
                    <Image
                      src={avatar.src}
                      alt={avatar.name}
                      width={48}
                      height={48}
                      className="rounded-lg"
                    />
                    <span className="max-w-full truncate text-[10px] font-bold text-slate-200">
                      {avatar.name}
                    </span>
                  </button>
                ))}
              </div>
            </div>
            {errorMsg && <p className="text-xs font-semibold text-rose-400">{errorMsg}</p>}
            <div className="flex justify-end gap-2.5 pt-2">
              <button
                type="button"
                onClick={closeModal}
                className="rounded-xl border border-slate-700 px-4 py-2 text-xs font-semibold text-slate-300"
              >
                Cancelar
              </button>
              <button
                type="submit"
                disabled={submitting}
                className="rounded-xl bg-orange-500 px-5 py-2 text-xs font-extrabold text-slate-950"
              >
                {submitting ? "Salvando…" : "Salvar Perfil"}
              </button>
            </div>
          </form>
        )}

        {/* MODAL 2: ALTERAR SENHA LOGADO */}
        {modal.kind === "change-password" && (
          <form onSubmit={handleChangePassword} className="space-y-4">
            <div className="flex items-start justify-between">
              <div>
                <span className="text-[11px] font-bold tracking-wider text-orange-400">
                  SEGURANÇA DA CONTA
                </span>
                <h3 className="font-display text-xl font-extrabold">Alterar Senha</h3>
              </div>
              <button type="button" onClick={closeModal} className="text-slate-400 hover:text-white">
                ✕
              </button>
            </div>
            <div className="space-y-3">
              <div>
                <label className="mb-1 block text-xs text-slate-300">Senha Atual</label>
                <input
                  type="password"
                  required
                  value={currentPassword}
                  onChange={(e) => setCurrentPassword(e.target.value)}
                  className="w-full rounded-xl border border-slate-700 bg-[#162033] px-3.5 py-2.5 text-sm text-white outline-none focus:border-sky-400"
                />
              </div>
              <div>
                <label className="mb-1 block text-xs text-slate-300">Nova Senha</label>
                <input
                  type="password"
                  required
                  value={newPassword}
                  onChange={(e) => setNewPassword(e.target.value)}
                  className="w-full rounded-xl border border-slate-700 bg-[#162033] px-3.5 py-2.5 text-sm text-white outline-none focus:border-sky-400"
                />
                <span className="mt-1 block text-[11px] text-slate-400">{PASSWORD_REQUIREMENTS_HINT}</span>
              </div>
              <div>
                <label className="mb-1 block text-xs text-slate-300">Confirmar Nova Senha</label>
                <input
                  type="password"
                  required
                  value={confirmPassword}
                  onChange={(e) => setConfirmPassword(e.target.value)}
                  className="w-full rounded-xl border border-slate-700 bg-[#162033] px-3.5 py-2.5 text-sm text-white outline-none focus:border-sky-400"
                />
              </div>
              <label className="flex items-center gap-2 text-xs text-slate-300">
                <input
                  type="checkbox"
                  checked={revokeOthers}
                  onChange={(e) => setRevokeOthers(e.target.checked)}
                />
                Encerrar sessões em outros navegadores e launchers
              </label>
            </div>
            {errorMsg && <p className="text-xs font-semibold text-rose-400">{errorMsg}</p>}
            <div className="flex justify-end gap-2.5">
              <button
                type="button"
                onClick={closeModal}
                className="rounded-xl border border-slate-700 px-4 py-2 text-xs font-semibold text-slate-300"
              >
                Cancelar
              </button>
              <button
                type="submit"
                disabled={submitting}
                className="rounded-xl bg-sky-400 px-5 py-2 text-xs font-extrabold text-slate-950"
              >
                {submitting ? "Atualizando…" : "Atualizar Senha"}
              </button>
            </div>
          </form>
        )}

        {/* MODAL 3: SESSÕES ATIVAS */}
        {modal.kind === "sessions" && (
          <div className="space-y-4">
            <div className="flex items-start justify-between">
              <div>
                <span className="text-[11px] font-bold tracking-wider text-sky-400">
                  DISPOSITIVOS CONECTADOS
                </span>
                <h3 className="font-display text-xl font-extrabold">Sessões Ativas</h3>
              </div>
              <button type="button" onClick={closeModal} className="text-slate-400 hover:text-white">
                ✕
              </button>
            </div>
            {loadingSessions ? (
              <p className="text-xs text-slate-400">Carregando sessões…</p>
            ) : sessions.length === 0 ? (
              <p className="text-xs text-slate-400">Nenhuma sessão ativa listada.</p>
            ) : (
              <div className="max-h-72 space-y-2 overflow-y-auto">
                {sessions.map((session) => (
                  <div
                    key={session.familyId}
                    className="flex items-center justify-between gap-3 rounded-xl border border-slate-800 bg-[#162033] p-3 text-xs"
                  >
                    <div className="min-w-0">
                      <b className="text-slate-100">{session.clientPlatform}</b>
                      <p className="truncate text-[11px] text-slate-400">
                        {session.deviceName ?? "Navegador / Dispositivo"}
                      </p>
                      <span className="text-[10px] text-slate-500">
                        Último uso:{" "}
                        {new Date(session.lastUsedAtUtc ?? session.createdAtUtc).toLocaleString("pt-BR")}
                      </span>
                    </div>
                    <button
                      type="button"
                      disabled={submitting}
                      onClick={() => void handleRevokeSession(session.familyId)}
                      className="rounded-lg border border-rose-800 px-2.5 py-1 text-[11px] font-semibold text-rose-300 hover:bg-rose-950"
                    >
                      Encerrar
                    </button>
                  </div>
                ))}
              </div>
            )}
            {errorMsg && <p className="text-xs text-rose-400">{errorMsg}</p>}
            <div className="flex justify-between pt-2">
              <button
                type="button"
                disabled={submitting}
                onClick={() => void handleRevokeAllOtherSessions()}
                className="rounded-xl border border-amber-700/70 bg-amber-950/30 px-4 py-2 text-xs font-bold text-amber-300"
              >
                Encerrar Todos Outros Dispositivos
              </button>
              <button
                type="button"
                onClick={closeModal}
                className="rounded-xl border border-slate-700 px-4 py-2 text-xs font-semibold text-slate-300"
              >
                Fechar
              </button>
            </div>
          </div>
        )}

        {/* MODAL 4: 2FA PREVIEW (FASE 2) */}
        {modal.kind === "2fa-preview" && (
          <div className="space-y-4">
            <div className="flex items-start justify-between">
              <div>
                <span className="rounded-full border border-amber-600 bg-amber-950/60 px-2.5 py-0.5 text-[10px] font-extrabold text-amber-300">
                  FASE 2 · FUTURO (UI PRONTA)
                </span>
                <h3 className="mt-1 font-display text-xl font-extrabold">
                  Autenticação em 2 Etapas (2FA)
                </h3>
              </div>
              <button type="button" onClick={closeModal} className="text-slate-400 hover:text-white">
                ✕
              </button>
            </div>
            <div className="flex items-center gap-4 rounded-xl border border-slate-800 bg-[#162033] p-4">
              <div className="flex h-24 w-24 shrink-0 items-center justify-center rounded-xl bg-slate-100 text-center text-[11px] font-extrabold text-slate-900">
                QR CODE
                <br />
                TOTP
              </div>
              <div className="space-y-2 text-xs">
                <p className="text-slate-300">
                  O fluxo visual e os campos de verificação em 2 etapas já estão preparados para a
                  próxima etapa de segurança da plataforma.
                </p>
                <div className="rounded-lg bg-[#0A0E17] px-3 py-2 font-mono-num text-amber-300">
                  Códigos exemplo: OF92-K4 · OF11-M8 · OF73-P2
                </div>
              </div>
            </div>
            <div className="flex justify-end">
              <button
                type="button"
                onClick={closeModal}
                className="rounded-xl bg-orange-500 px-5 py-2 text-xs font-extrabold text-slate-950"
              >
                Entendi
              </button>
            </div>
          </div>
        )}

        {/* MODAL 5: DESATIVAR CONTA (LGPD) */}
        {modal.kind === "deactivate-account" && (
          <form onSubmit={handleDeactivate} className="space-y-4">
            <div className="flex items-start justify-between">
              <div>
                <span className="text-[11px] font-bold tracking-wider text-rose-400">
                  ENCERRAMENTO DE CONTA (LGPD)
                </span>
                <h3 className="font-display text-xl font-extrabold">Desativar sua conta ON FIRE?</h3>
              </div>
              <button type="button" onClick={closeModal} className="text-slate-400 hover:text-white">
                ✕
              </button>
            </div>
            <p className="text-xs leading-relaxed text-slate-300">
              Todas as sessões serão revogadas e seu perfil deixará de aparecer nas buscas da
              plataforma. Informe sua senha atual para confirmar.
            </p>
            <input
              type="password"
              required
              value={deactivatePassword}
              onChange={(e) => setDeactivatePassword(e.target.value)}
              placeholder="Confirme sua senha atual"
              className="w-full rounded-xl border border-rose-800/70 bg-[#162033] px-3.5 py-2.5 text-sm text-white outline-none"
            />
            {errorMsg && <p className="text-xs font-semibold text-rose-400">{errorMsg}</p>}
            <div className="flex justify-end gap-2.5">
              <button
                type="button"
                onClick={closeModal}
                className="rounded-xl border border-slate-700 px-4 py-2 text-xs font-semibold text-slate-300"
              >
                Cancelar
              </button>
              <button
                type="submit"
                disabled={submitting}
                className="rounded-xl bg-rose-600 px-4 py-2 text-xs font-extrabold text-white"
              >
                {submitting ? "Desativando…" : "Confirmar Desativação"}
              </button>
            </div>
          </form>
        )}

        {/* MODAL 6: CONFIRMAR REMOVER AMIGO */}
        {modal.kind === "confirm-remove-friend" && (
          <div className="space-y-4">
            <h3 className="font-display text-xl font-extrabold">
              Remover {modal.friend.playerName}?
            </h3>
            <p className="text-xs leading-relaxed text-slate-300">
              Vocês deixarão de aparecer na lista de amigos e o chat 1:1 ficará indisponível até que
              uma nova solicitação seja aceita.
            </p>
            {errorMsg && <p className="text-xs text-rose-400">{errorMsg}</p>}
            <div className="flex justify-end gap-2.5">
              <button
                type="button"
                onClick={closeModal}
                className="rounded-xl border border-slate-700 px-4 py-2 text-xs font-semibold text-slate-300"
              >
                Cancelar
              </button>
              <button
                type="button"
                disabled={submitting}
                onClick={() =>
                  void handleConfirmRemoveFriend(modal.friend.userId, modal.friend.playerName)
                }
                className="rounded-xl bg-orange-500 px-4 py-2 text-xs font-extrabold text-slate-950"
              >
                Remover Amigo
              </button>
            </div>
          </div>
        )}

        {/* MODAL 7: CONFIRMAR BLOQUEAR JOGADOR */}
        {modal.kind === "confirm-block" && (
          <div className="space-y-4">
            <h3 className="font-display text-xl font-extrabold text-rose-300">
              Bloquear {modal.player.playerName}?
            </h3>
            <p className="text-xs leading-relaxed text-slate-300">
              Bloquear encerra a amizade imediatamente, cancela pedidos pendentes e impede qualquer
              nova mensagem ou solicitação deste usuário.
            </p>
            {errorMsg && <p className="text-xs text-rose-400">{errorMsg}</p>}
            <div className="flex justify-end gap-2.5">
              <button
                type="button"
                onClick={closeModal}
                className="rounded-xl border border-slate-700 px-4 py-2 text-xs font-semibold text-slate-300"
              >
                Cancelar
              </button>
              <button
                type="button"
                disabled={submitting}
                onClick={() => void handleConfirmBlock(modal.player.userId, modal.player.playerName)}
                className="rounded-xl bg-rose-600 px-4 py-2 text-xs font-extrabold text-white"
              >
                Confirmar Bloqueio
              </button>
            </div>
          </div>
        )}

        {/* MODAL 8: CHECKOUT (R$ 0,00 DIRETO SEM SALDO OU GATEWAY FASE 2) */}
        {modal.kind === "checkout" && (() => {
          const isFreeCheckout = cart.length > 0 && cartTotalCents <= 0;

          async function handleConfirmCheckout() {
            if (cart.length === 0) return;
            setSubmitting(true);
            setErrorMsg("");
            try {
              const result = await apiFetch<{
                succeeded: boolean;
                paymentSkipped: boolean;
                message: string;
              }>("/api/platform/store/checkout", {
                method: "POST",
                body: JSON.stringify({
                  gameSlugs: cart.map((item) => item.slug),
                  paymentMethod: isFreeCheckout ? "free" : paymentMethod,
                }),
              });
              clearCart();
              void refreshNotifications();
              void refreshWishlist();
              pushToast({
                title: "Pedido Concluído!",
                body: result.message,
                tone: "success",
              });
              closeModal();
              router.push("/biblioteca");
            } catch (err) {
              setErrorMsg(
                err instanceof Error
                  ? err.message
                  : "Não foi possível concluir o pedido no momento.",
              );
            } finally {
              setSubmitting(false);
            }
          }

          return (
            <div className="space-y-4">
              <div className="flex items-start justify-between">
                <div>
                  <span
                    className={`rounded-full border px-2.5 py-0.5 text-[10px] font-extrabold ${
                      isFreeCheckout
                        ? "border-emerald-600 bg-emerald-950/60 text-emerald-300"
                        : "border-amber-600 bg-amber-950/60 text-amber-300"
                    }`}
                  >
                    {isFreeCheckout
                      ? "PEDIDO GRATUITO · SEM COBRANÇA"
                      : "FASE 2 · API PAGAMENTOS"}
                  </span>
                  <h3 className="mt-1 font-display text-xl font-extrabold">Finalizar Compra</h3>
                </div>
                <button type="button" onClick={closeModal} className="text-slate-400 hover:text-white">
                  ✕
                </button>
              </div>
              <div className="space-y-2 rounded-xl border border-slate-800 bg-[#162033] p-3.5 text-xs">
                <div className="flex justify-between">
                  <span className="text-slate-300">Itens no carrinho</span>
                  <b>{cart.length}</b>
                </div>
                <div className="flex justify-between">
                  <span className="text-slate-300">Total a pagar</span>
                  <b className="font-mono-num text-sm text-emerald-400">
                    {formatPriceCents(cartTotalCents)}
                  </b>
                </div>
              </div>

              {!isFreeCheckout && (
                <>
                  <div className="grid grid-cols-3 gap-2 text-xs font-bold">
                    {(
                      [
                        { id: "pix", label: "Pix Instantâneo" },
                        { id: "card", label: "Cartão" },
                        { id: "wallet", label: "Saldo Carteira" },
                      ] as const
                    ).map((method) => (
                      <button
                        key={method.id}
                        type="button"
                        onClick={() => setPaymentMethod(method.id)}
                        className={`rounded-xl border py-2.5 ${
                          paymentMethod === method.id
                            ? "border-sky-400 bg-sky-400/15 text-sky-300"
                            : "border-slate-700 bg-[#162033] text-slate-300"
                        }`}
                      >
                        {method.label}
                      </button>
                    ))}
                  </div>
                  <p className="text-[11px] text-slate-400">
                    Itens pagos aguardam o gateway da Fase 2 ({paymentMethod.toUpperCase()}). Jogos
                    gratuitos (R$ 0,00) são liberados imediatamente sem exigir saldo.
                  </p>
                </>
              )}

              {isFreeCheckout && (
                <p className="rounded-xl border border-emerald-700/50 bg-emerald-950/30 p-3 text-[11px] text-emerald-200">
                  Pedido de <b>R$ 0,00</b>: nenhum saldo ou método de pagamento é exigido. Ao
                  confirmar, o título é liberado na sua Biblioteca imediatamente.
                </p>
              )}

              {errorMsg && (
                <p className="rounded-xl border border-rose-800 bg-rose-950/50 px-3 py-2 text-xs text-rose-300">
                  {errorMsg}
                </p>
              )}

              <div className="flex justify-end gap-2.5">
                <button
                  type="button"
                  onClick={closeModal}
                  className="rounded-xl border border-slate-700 px-4 py-2 text-xs font-semibold text-slate-300"
                >
                  Voltar
                </button>
                <button
                  type="button"
                  disabled={submitting || cart.length === 0}
                  onClick={() => void handleConfirmCheckout()}
                  className="rounded-xl bg-orange-500 px-5 py-2 text-xs font-extrabold text-slate-950 hover:bg-orange-400 disabled:opacity-50"
                >
                  {submitting
                    ? "Processando…"
                    : isFreeCheckout
                      ? "Finalizar Compra Gratuita ✓"
                      : "Confirmar Pagamento"}
                </button>
              </div>
            </div>
          );
        })()}

        {/* MODAL 9: VENDER / ANUNCIAR ITEM NO MERCADO (FASE 2 · SEM "INVESTIR") */}
        {modal.kind === "sell-item" && (
          <div className="space-y-4">
            <div className="flex items-start justify-between">
              <div>
                <span className="rounded-full border border-amber-600 bg-amber-950/60 px-2.5 py-0.5 text-[10px] font-extrabold text-amber-300">
                  FASE 2 · MERCADO DE ITENS
                </span>
                <h3 className="mt-1 font-display text-xl font-extrabold">
                  Anunciar {modal.item.name}
                </h3>
              </div>
              <button type="button" onClick={closeModal} className="text-slate-400 hover:text-white">
                ✕
              </button>
            </div>
            <p className="text-xs text-slate-400">Jogo: {modal.item.gameTitle}</p>
            <div>
              <label className="mb-1 block text-xs font-semibold text-slate-300">
                Preço de venda desejado (R$)
              </label>
              <input
                type="number"
                step="0.10"
                min="1"
                value={sellPriceBrl}
                onChange={(e) => setSellPriceBrl(e.target.value)}
                className="w-full rounded-xl border border-slate-700 bg-[#162033] px-3.5 py-2.5 font-mono-num text-sm text-white outline-none focus:border-sky-400"
              />
            </div>
            <div className="rounded-xl border border-slate-800 bg-[#162033] p-3 text-xs">
              <div className="flex justify-between text-slate-300">
                <span>Taxa estimada da plataforma (5%)</span>
                <span>
                  {formatPriceCents(Math.round((Number(sellPriceBrl || 0) * 100) * 0.05))}
                </span>
              </div>
              <div className="mt-1.5 flex justify-between font-bold text-emerald-400">
                <span>Valor líquido na sua Carteira</span>
                <span>
                  {formatPriceCents(Math.round((Number(sellPriceBrl || 0) * 100) * 0.95))}
                </span>
              </div>
            </div>
            <div className="flex justify-end gap-2.5">
              <button
                type="button"
                onClick={closeModal}
                className="rounded-xl border border-slate-700 px-4 py-2 text-xs font-semibold text-slate-300"
              >
                Cancelar
              </button>
              <button
                type="button"
                onClick={() => {
                  pushToast({
                    title: "Anúncio de Mercado (Fase 2)",
                    body: `Fluxo de venda para ${modal.item.name} preparado para integração do Mercado.`,
                    tone: "info",
                  });
                  closeModal();
                }}
                className="rounded-xl bg-sky-400 px-5 py-2 text-xs font-extrabold text-slate-950"
              >
                Publicar Anúncio
              </button>
            </div>
          </div>
        )}

        {/* MODAL 10: PATCH NOTES */}
        {modal.kind === "patch-notes" && (
          <div className="space-y-4">
            <div className="flex items-start justify-between">
              <div>
                <span className="text-[11px] font-bold tracking-wider text-sky-400">
                  NOTAS DA ATUALIZAÇÃO · {modal.version}
                </span>
                <h3 className="font-display text-xl font-extrabold">{modal.title}</h3>
              </div>
              <button type="button" onClick={closeModal} className="text-slate-400 hover:text-white">
                ✕
              </button>
            </div>
            <div className="space-y-2 rounded-xl border border-slate-800 bg-[#162033] p-4 text-xs text-slate-300">
              {(() => {
                try {
                  const parsed = modal.changelogJson
                    ? (JSON.parse(modal.changelogJson) as Array<{
                        version?: string;
                        date?: string;
                        highlights?: string[];
                      }>)
                    : [];
                  if (parsed.length === 0) {
                    return <p>Melhorias gerais de desempenho e estabilidade.</p>;
                  }
                  return parsed.map((entry, idx) => (
                    <div key={idx} className="space-y-1">
                      <b className="text-sky-300">
                        {entry.version} ({entry.date})
                      </b>
                      <ul className="list-disc pl-4 text-slate-300">
                        {(entry.highlights ?? []).map((h, i) => (
                          <li key={i}>{h}</li>
                        ))}
                      </ul>
                    </div>
                  ));
                } catch {
                  return <p>Melhorias gerais de estabilidade.</p>;
                }
              })()}
            </div>
            <div className="flex justify-end">
              <button
                type="button"
                onClick={closeModal}
                className="rounded-xl bg-orange-500 px-5 py-2 text-xs font-extrabold text-slate-950"
              >
                Fechar
              </button>
            </div>
          </div>
        )}

        {/* MODAL 11: SESSÃO EXPIRADA */}
        {modal.kind === "session-expired" && (
          <div className="space-y-4">
            <h3 className="font-display text-xl font-extrabold">Sua sessão expirou</h3>
            <p className="text-xs text-slate-300">
              Por segurança, entre novamente para continuar jogando ou acessando sua conta ON FIRE.
            </p>
            <div className="flex justify-end gap-2.5">
              <button
                type="button"
                onClick={closeModal}
                className="rounded-xl border border-slate-700 px-4 py-2 text-xs font-semibold text-slate-300"
              >
                Continuar na Loja
              </button>
              <Link
                href="/entrar"
                onClick={closeModal}
                className="rounded-xl bg-orange-500 px-5 py-2 text-xs font-extrabold text-slate-950"
              >
                Fazer Login Novamente
              </Link>
            </div>
          </div>
        )}
      </div>
    </div>
  );
}
