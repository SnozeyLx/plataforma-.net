"use client";

import Image from "next/image";
import Link from "next/link";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { usePlatform } from "@/components/platform-provider";
import { apiFetch, resolveAvatarPath } from "@/lib/platform-api";
import type {
  ChatHistoryResponse,
  ChatMessageItem,
  PlayerSearchResult,
} from "@/lib/platform-types";
import { formatPriceCents } from "@/lib/store-catalog";

type FriendsTab = "friends" | "search" | "requests" | "blocked";

function mergeMessages(
  current: ChatMessageItem[],
  incoming: ChatMessageItem[],
): ChatMessageItem[] {
  const map = new Map<string, ChatMessageItem>();
  for (const item of current) map.set(item.messageId, item);
  for (const item of incoming) map.set(item.messageId, item);
  return Array.from(map.values()).sort((a, b) =>
    a.createdAtUtc.localeCompare(b.createdAtUtc),
  );
}

export function PlatformDrawers() {
  const {
    user,
    activeDrawer,
    setActiveDrawer,
    friends,
    incomingRequests,
    outgoingRequests,
    blockedPlayers,
    conversations,
    notifications,
    cart,
    removeFromCart,
    markNotificationRead,
    markAllNotificationsRead,
    refreshSocialData,
    openModal,
    pushToast,
    activeChatFriendId,
    setActiveChatFriendId,
    chatConnection,
    chatConnectionStatus,
    registerIncomingMessageListener,
  } = usePlatform();

  const [friendsTab, setFriendsTab] = useState<FriendsTab>("friends");
  const [searchQuery, setSearchQuery] = useState("");
  const [searchResults, setSearchResults] = useState<PlayerSearchResult[]>([]);
  const [searching, setSearching] = useState(false);

  const [messages, setMessages] = useState<ChatMessageItem[]>([]);
  const [loadingMessages, setLoadingMessages] = useState(false);
  const [page, setPage] = useState(1);
  const [hasMore, setHasMore] = useState(false);
  const [draft, setDraft] = useState("");
  const [sending, setSending] = useState(false);
  const endRef = useRef<HTMLDivElement | null>(null);

  useEffect(() => {
    if (activeDrawer === "none") return;
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key === "Escape") setActiveDrawer("none");
    };
    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, [activeDrawer, setActiveDrawer]);

  const activeFriend = useMemo(
    () => friends.find((f) => f.userId === activeChatFriendId) ?? null,
    [friends, activeChatFriendId],
  );

  const loadOlderHistory = useCallback(
    async (friendUserId: string, targetPage: number) => {
      setLoadingMessages(true);
      try {
        const res = await apiFetch<ChatHistoryResponse>(
          `/api/platform/chat/conversations/${encodeURIComponent(friendUserId)}/messages?page=${targetPage}&pageSize=35`,
        );
        setHasMore(res.hasMore);
        setPage(res.page);
        setMessages((current) => mergeMessages(res.messages, current));
      } catch (err) {
        pushToast({
          title: "Erro ao carregar mensagens",
          body: err instanceof Error ? err.message : undefined,
          tone: "error",
        });
      } finally {
        setLoadingMessages(false);
      }
    },
    [pushToast],
  );

  useEffect(() => {
    if (activeDrawer !== "friends" || !activeChatFriendId || !user) return;
    let active = true;
    void apiFetch<ChatHistoryResponse>(
      `/api/platform/chat/conversations/${encodeURIComponent(activeChatFriendId)}/messages?page=1&pageSize=35`,
    )
      .then((res) => {
        if (!active) return;
        setHasMore(res.hasMore);
        setPage(res.page);
        setMessages(mergeMessages([], res.messages));
      })
      .catch(() => {});

    void apiFetch(`/api/platform/chat/conversations/${encodeURIComponent(activeChatFriendId)}/read`, {
      method: "POST",
    }).then(() => refreshSocialData()).catch(() => {});

    if (chatConnection && chatConnectionStatus === "connected") {
      void chatConnection.invoke("JoinConversation", activeChatFriendId).catch(() => {});
    }

    const unsub = registerIncomingMessageListener((message) => {
      if (
        message.senderUserId === activeChatFriendId ||
        message.recipientUserId === activeChatFriendId
      ) {
        setMessages((cur) => mergeMessages(cur, [message]));
        if (message.senderUserId === activeChatFriendId) {
          void apiFetch(
            `/api/platform/chat/conversations/${encodeURIComponent(activeChatFriendId)}/read`,
            { method: "POST" },
          ).then(() => refreshSocialData()).catch(() => {});
        }
      }
    });

    return () => {
      active = false;
      unsub();
      if (chatConnection && chatConnectionStatus === "connected") {
        void chatConnection.invoke("LeaveConversation", activeChatFriendId).catch(() => {});
      }
    };
  }, [
    activeDrawer,
    activeChatFriendId,
    chatConnection,
    chatConnectionStatus,
    refreshSocialData,
    registerIncomingMessageListener,
    user,
  ]);

  useEffect(() => {
    endRef.current?.scrollIntoView({ behavior: "smooth" });
  }, [messages.length]);

  useEffect(() => {
    if (friendsTab !== "search") return;
    const trimmed = searchQuery.trim();
    if (!/^[a-zA-Z0-9_]{3,24}$/.test(trimmed)) {
      return;
    }
    const handle = setTimeout(async () => {
      setSearching(true);
      try {
        const res = await apiFetch<PlayerSearchResult[]>(
          `/api/platform/friends/search?q=${encodeURIComponent(trimmed)}`,
        );
        setSearchResults(res);
      } catch {
        setSearchResults([]);
      } finally {
        setSearching(false);
      }
    }, 280);
    return () => clearTimeout(handle);
  }, [friendsTab, searchQuery]);

  const effectiveSearchResults = /^[a-zA-Z0-9_]{3,24}$/.test(searchQuery.trim())
    ? searchResults
    : [];

  async function handleSendMessage() {
    if (!activeChatFriendId || !draft.trim() || sending) return;
    if (!chatConnection || chatConnectionStatus !== "connected") {
      pushToast({
        title: "Chat reconectando",
        body: "Aguarde a conexão em tempo real restabelecer para enviar.",
        tone: "warning",
      });
      return;
    }
    setSending(true);
    try {
      await chatConnection.invoke("SendMessage", activeChatFriendId, draft.trim());
      setDraft("");
    } catch (err) {
      pushToast({
        title: "Falha ao enviar mensagem",
        body: err instanceof Error ? err.message : undefined,
        tone: "error",
      });
    } finally {
      setSending(false);
    }
  }

  async function handleFriendAction(url: string, method: "POST" | "DELETE" | "PUT", body?: unknown, successTitle?: string) {
    try {
      await apiFetch(url, {
        method,
        ...(body ? { body: JSON.stringify(body) } : {}),
      });
      await refreshSocialData();
      if (successTitle) pushToast({ title: successTitle, tone: "success" });
    } catch (err) {
      pushToast({
        title: "Operação não concluída",
        body: err instanceof Error ? err.message : undefined,
        tone: "error",
      });
    }
  }

  useEffect(() => {
    if (activeDrawer === "none") return;
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key === "Escape") {
        setActiveDrawer("none");
      }
    };
    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, [activeDrawer, setActiveDrawer]);

  if (activeDrawer === "none") return null;

  const cartTotalCents = cart.reduce((acc, item) => {
    const net =
      item.discountPercent > 0
        ? Math.round(item.priceCents * (1 - item.discountPercent / 100))
        : item.priceCents;
    return acc + net;
  }, 0);

  return (
    <div className="fixed inset-0 z-50 flex justify-end bg-black/65 backdrop-blur-xs">
      <div
        className="flex-1"
        onClick={() => setActiveDrawer("none")}
        aria-hidden="true"
      />
      <aside className="flex h-full w-full max-w-[430px] flex-col border-l border-slate-800 bg-[#0D1321] text-slate-100 shadow-2xl">
        {/* DRAWER NOTIFICAÇÕES */}
        {activeDrawer === "notifications" && (
          <>
            <div className="flex items-center justify-between border-b border-slate-800 px-5 py-4">
              <div>
                <span className="text-[11px] font-bold tracking-wider text-sky-400">
                  SINO · NOTIFICAÇÕES
                </span>
                <h2 className="font-display text-lg font-extrabold">
                  Notificações ({notifications.unreadCount} novas)
                </h2>
              </div>
              <button
                type="button"
                onClick={() => setActiveDrawer("none")}
                className="rounded-lg border border-slate-700 px-2.5 py-1 text-xs text-slate-300 hover:bg-slate-800"
              >
                ✕
              </button>
            </div>
            <div className="flex-1 space-y-2.5 overflow-y-auto p-4">
              {!user ? (
                <div className="rounded-xl border border-dashed border-slate-700 p-6 text-center text-sm text-slate-400">
                  Faça login para acompanhar pedidos de amizade, alertas de promoções e novidades.
                </div>
              ) : notifications.items.length === 0 ? (
                <div className="rounded-xl border border-dashed border-slate-700 p-6 text-center text-sm text-slate-400">
                  Tudo em dia por aqui. Nenhuma notificação pendente.
                </div>
              ) : (
                notifications.items.map((item) => (
                  <div
                    key={item.id}
                    onClick={() => void markNotificationRead(item.id)}
                    className={`cursor-pointer rounded-xl border p-3.5 transition ${
                      item.isRead
                        ? "border-slate-800 bg-[#111827]/70"
                        : "border-sky-500/50 bg-[#162033]"
                    }`}
                  >
                    <div className="flex items-center justify-between gap-2">
                      <b className="text-sm text-slate-100">{item.title}</b>
                      {!item.isRead && (
                        <span className="h-2 w-2 rounded-full bg-orange-500" />
                      )}
                    </div>
                    <p className="mt-1 text-xs text-slate-400">{item.body}</p>
                    {item.actionPath && (
                      <Link
                        href={item.actionPath === "/amigos" ? "/chat" : item.actionPath}
                        onClick={() => setActiveDrawer("none")}
                        className="mt-2 inline-block text-xs font-semibold text-sky-400 hover:underline"
                      >
                        Abrir →
                      </Link>
                    )}
                  </div>
                ))
              )}
            </div>
            {user && notifications.unreadCount > 0 && (
              <div className="border-t border-slate-800 p-4">
                <button
                  type="button"
                  onClick={() => void markAllNotificationsRead()}
                  className="w-full rounded-xl border border-slate-700 bg-[#162033] py-2.5 text-sm font-semibold text-slate-100 hover:border-sky-400"
                >
                  Marcar todas como lidas
                </button>
              </div>
            )}
          </>
        )}

        {/* DRAWER CARRINHO */}
        {activeDrawer === "cart" && (
          <>
            <div className="flex items-center justify-between border-b border-slate-800 px-5 py-4">
              <div>
                <span className="text-[11px] font-bold tracking-wider text-orange-400">
                  SACOLA DA LOJA
                </span>
                <h2 className="font-display text-lg font-extrabold">
                  Seu Carrinho ({cart.length})
                </h2>
              </div>
              <button
                type="button"
                onClick={() => setActiveDrawer("none")}
                className="rounded-lg border border-slate-700 px-2.5 py-1 text-xs text-slate-300 hover:bg-slate-800"
              >
                ✕
              </button>
            </div>
            <div className="flex-1 space-y-3 overflow-y-auto p-4">
              {cart.length === 0 ? (
                <div className="rounded-xl border border-dashed border-slate-700 p-6 text-center">
                  <p className="text-sm font-semibold text-slate-200">Seu carrinho está vazio</p>
                  <p className="mt-1 text-xs text-slate-400">
                    Explore o catálogo da loja para adicionar jogos WebGL ou para PC.
                  </p>
                  <Link
                    href="/loja"
                    onClick={() => setActiveDrawer("none")}
                    className="mt-4 inline-block rounded-lg bg-sky-400 px-4 py-2 text-xs font-bold text-slate-950"
                  >
                    Explorar Loja
                  </Link>
                </div>
              ) : (
                cart.map((item) => (
                  <div
                    key={item.id}
                    className="flex items-center justify-between gap-3 rounded-xl border border-slate-800 bg-[#111827] p-3.5"
                  >
                    <div>
                      <p className="text-sm font-bold text-slate-100">{item.title}</p>
                      <p className="text-xs text-slate-400">{item.subtitle}</p>
                    </div>
                    <div className="text-right">
                      <p className="font-mono-num text-sm font-bold text-sky-400">
                        {formatPriceCents(item.priceCents, item.discountPercent)}
                      </p>
                      <button
                        type="button"
                        onClick={() => removeFromCart(item.id)}
                        className="mt-1 text-[11px] text-rose-400 hover:underline"
                      >
                        Remover
                      </button>
                    </div>
                  </div>
                ))
              )}
            </div>
            {cart.length > 0 && (
              <div className="space-y-3 border-t border-slate-800 bg-[#111827] p-4">
                <div className="flex items-center justify-between text-sm">
                  <span className="text-slate-400">Total estimado</span>
                  <span className="font-mono-num text-lg font-extrabold text-emerald-400">
                    {formatPriceCents(cartTotalCents)}
                  </span>
                </div>
                <button
                  type="button"
                  onClick={() => openModal({ kind: "checkout" })}
                  className="w-full rounded-xl bg-orange-500 py-3 text-sm font-extrabold text-slate-950 hover:bg-orange-400"
                >
                  {cartTotalCents <= 0
                    ? "Finalizar Compra Gratuita (R$ 0,00)"
                    : "Finalizar Compra"}
                </button>
              </div>
            )}
          </>
        )}

        {/* DRAWER AMIGOS & CHAT 1:1 */}
        {activeDrawer === "friends" && (
          <>
            <div className="flex items-center justify-between border-b border-slate-800 px-5 py-4">
              <div>
                <span className="text-[11px] font-bold tracking-wider text-sky-400">
                  SOCIAL &amp; CHAT 1:1
                </span>
                <h2 className="font-display text-lg font-extrabold">
                  {activeFriend ? `Chat · ${activeFriend.playerName}` : "Amigos & Conversas"}
                </h2>
              </div>
              <div className="flex items-center gap-2">
                <Link
                  href="/chat"
                  onClick={() => setActiveDrawer("none")}
                  className="rounded-lg border border-slate-700 bg-[#162033] px-2.5 py-1 text-[11px] font-semibold text-sky-400 hover:border-sky-400"
                >
                  Expandir ↗
                </Link>
                <button
                  type="button"
                  onClick={() => setActiveDrawer("none")}
                  className="rounded-lg border border-slate-700 px-2.5 py-1 text-xs text-slate-300 hover:bg-slate-800"
                >
                  ✕
                </button>
              </div>
            </div>

            {!user ? (
              <div className="p-6 text-center">
                <p className="text-sm text-slate-300">
                  Entre na sua conta ON FIRE para conversar com seus amigos e gerenciar solicitações.
                </p>
                <Link
                  href="/entrar"
                  onClick={() => setActiveDrawer("none")}
                  className="mt-4 inline-block rounded-xl bg-orange-500 px-5 py-2.5 text-sm font-bold text-slate-950"
                >
                  Entrar Agora
                </Link>
              </div>
            ) : activeFriend ? (
              /* VISUALIZAÇÃO CHAT 1:1 DENTRO DO DRAWER */
              <div className="flex min-h-0 flex-1 flex-col">
                <div className="flex items-center justify-between border-b border-slate-800 bg-[#111827] px-4 py-2.5 text-xs">
                  <button
                    type="button"
                    onClick={() => setActiveChatFriendId(null)}
                    className="font-semibold text-sky-400 hover:underline"
                  >
                    ← Voltar para Amigos
                  </button>
                  <div className="flex items-center gap-2">
                    <Link
                      href={`/u/${encodeURIComponent(activeFriend.playerName)}`}
                      onClick={() => setActiveDrawer("none")}
                      className="text-slate-300 hover:text-white"
                    >
                      Perfil
                    </Link>
                    <button
                      type="button"
                      onClick={() =>
                        openModal({
                          kind: "confirm-remove-friend",
                          friend: {
                            userId: activeFriend.userId,
                            playerName: activeFriend.playerName,
                          },
                        })
                      }
                      className="text-amber-400 hover:underline"
                    >
                      Remover
                    </button>
                    <button
                      type="button"
                      onClick={() =>
                        openModal({
                          kind: "confirm-block",
                          player: {
                            userId: activeFriend.userId,
                            playerName: activeFriend.playerName,
                          },
                        })
                      }
                      className="text-rose-400 hover:underline"
                    >
                      Bloquear
                    </button>
                  </div>
                </div>

                {chatConnectionStatus !== "connected" && (
                  <div className="bg-amber-950/60 px-4 py-1.5 text-[11px] font-medium text-amber-300">
                    {chatConnectionStatus === "reconnecting"
                      ? "Reconectando chat em tempo real…"
                      : "Chat offline no momento — tentando conectar…"}
                  </div>
                )}

                <div className="flex-1 space-y-2.5 overflow-y-auto p-4">
                  {hasMore && (
                    <button
                      type="button"
                      disabled={loadingMessages}
                      onClick={() => void loadOlderHistory(activeFriend.userId, page + 1)}
                      className="mx-auto block rounded-full border border-slate-700 bg-[#111827] px-3 py-1 text-[11px] text-sky-400"
                    >
                      ↑ Carregar mensagens anteriores
                    </button>
                  )}
                  {messages.length === 0 && !loadingMessages ? (
                    <div className="rounded-xl border border-dashed border-slate-800 p-5 text-center text-xs text-slate-400">
                      Nenhuma mensagem ainda. Diga olá para {activeFriend.playerName}!
                    </div>
                  ) : (
                    messages.map((msg) => {
                      const mine = msg.senderUserId === user.userId;
                      return (
                        <div
                          key={msg.messageId}
                          className={`max-w-[85%] rounded-2xl px-3.5 py-2.5 text-xs leading-relaxed ${
                            mine
                              ? "ml-auto border border-sky-400/50 bg-blue-900/70 text-slate-50"
                              : "mr-auto border border-slate-800 bg-[#162033] text-slate-200"
                          }`}
                        >
                          <p className="whitespace-pre-wrap break-words">{msg.content}</p>
                          <span className="mt-1 block text-[10px] text-slate-400">
                            {new Date(msg.createdAtUtc).toLocaleTimeString("pt-BR", {
                              hour: "2-digit",
                              minute: "2-digit",
                            })}
                          </span>
                        </div>
                      );
                    })
                  )}
                  <div ref={endRef} />
                </div>

                <div className="border-t border-slate-800 bg-[#111827] p-3">
                  <div className="mb-1.5 flex items-center justify-between text-[10px] text-slate-400">
                    <span>Convites de partida ocorrem apenas dentro do jogo</span>
                    <span className="font-mono-num">{draft.length} / 2000</span>
                  </div>
                  <div className="flex gap-2">
                    <input
                      type="text"
                      maxLength={2000}
                      value={draft}
                      onChange={(e) => setDraft(e.target.value)}
                      onKeyDown={(e) => {
                        if (e.key === "Enter" && !e.shiftKey) {
                          e.preventDefault();
                          void handleSendMessage();
                        }
                      }}
                      placeholder={`Mensagem para ${activeFriend.playerName}…`}
                      className="flex-1 rounded-xl border border-slate-700 bg-[#162033] px-3 py-2 text-xs text-white outline-none focus:border-sky-400"
                    />
                    <button
                      type="button"
                      disabled={sending || !draft.trim()}
                      onClick={() => void handleSendMessage()}
                      className="rounded-xl bg-orange-500 px-3.5 py-2 text-xs font-extrabold text-slate-950 disabled:opacity-50"
                    >
                      Enviar
                    </button>
                  </div>
                </div>
              </div>
            ) : (
              /* 4 ABAS DE AMIGOS */
              <div className="flex min-h-0 flex-1 flex-col">
                <div className="grid grid-cols-4 gap-1 border-b border-slate-800 bg-[#111827] p-2 text-[11px] font-bold">
                  {(
                    [
                      { id: "friends", label: `Amigos (${friends.length})` },
                      { id: "search", label: "Encontrar" },
                      {
                        id: "requests",
                        label: `Pedidos (${incomingRequests.length + outgoingRequests.length})`,
                      },
                      { id: "blocked", label: `Bloq. (${blockedPlayers.length})` },
                    ] as const
                  ).map((tab) => (
                    <button
                      key={tab.id}
                      type="button"
                      onClick={() => setFriendsTab(tab.id)}
                      className={`rounded-lg py-1.5 transition ${
                        friendsTab === tab.id
                          ? "border border-sky-400/50 bg-[#162033] text-sky-400"
                          : "text-slate-400 hover:text-slate-200"
                      }`}
                    >
                      {tab.label}
                    </button>
                  ))}
                </div>

                <div className="flex-1 space-y-2.5 overflow-y-auto p-4">
                  <div className="rounded-lg border border-sky-500/30 bg-sky-950/30 px-3 py-2 text-[11px] text-sky-200">
                    Convites para jogar acontecem <b>apenas dentro do próprio jogo</b>.
                  </div>

                  {friendsTab === "friends" &&
                    (friends.length === 0 ? (
                      <div className="rounded-xl border border-dashed border-slate-700 p-6 text-center text-xs text-slate-400">
                        Você ainda não adicionou amigos. Use a aba <b>Encontrar</b> para buscar pela gamertag.
                      </div>
                    ) : (
                      friends.map((friend) => {
                        const conv = conversations.find((c) => c.friendUserId === friend.userId);
                        return (
                          <div
                            key={friend.userId}
                            className="flex items-center justify-between gap-2 rounded-xl border border-slate-800 bg-[#111827] p-3"
                          >
                            <div className="flex min-w-0 items-center gap-2.5">
                              <Image
                                src={resolveAvatarPath(friend.profileIconId)}
                                alt={friend.playerName}
                                width={36}
                                height={36}
                                className="rounded-lg border border-slate-700"
                              />
                              <div className="min-w-0">
                                <div className="flex items-center gap-1.5">
                                  <span
                                    className={`h-2 w-2 rounded-full ${
                                      friend.isOnline ? "bg-emerald-400" : "bg-slate-600"
                                    }`}
                                  />
                                  <Link
                                    href={`/u/${encodeURIComponent(friend.playerName)}`}
                                    onClick={() => setActiveDrawer("none")}
                                    className="truncate text-sm font-bold hover:text-sky-400"
                                  >
                                    {friend.playerName}
                                  </Link>
                                </div>
                                <p className="truncate text-[11px] text-slate-400">
                                  {conv?.lastMessageContent ?? (friend.isOnline ? "Online agora" : "Offline")}
                                </p>
                              </div>
                            </div>
                            <div className="flex items-center gap-1.5">
                              {friend.unreadCount > 0 && (
                                <span className="rounded-full bg-orange-500 px-2 py-0.5 text-[10px] font-extrabold text-slate-950">
                                  {friend.unreadCount}
                                </span>
                              )}
                              <button
                                type="button"
                                onClick={() => setActiveChatFriendId(friend.userId)}
                                className="rounded-lg bg-sky-400 px-2.5 py-1.5 text-xs font-bold text-slate-950"
                              >
                                Chat
                              </button>
                            </div>
                          </div>
                        );
                      })
                    ))}

                  {friendsTab === "search" && (
                    <div className="space-y-3">
                      <input
                        type="text"
                        value={searchQuery}
                        onChange={(e) => setSearchQuery(e.target.value)}
                        placeholder="Gamertag (mín. 3 letras/números/_)"
                        className="w-full rounded-xl border border-slate-700 bg-[#111827] px-3 py-2.5 text-xs text-white outline-none focus:border-sky-400"
                      />
                      {searching && <p className="text-xs text-slate-400">Buscando…</p>}
                      {!searching && searchQuery.trim().length >= 3 && effectiveSearchResults.length === 0 && (
                        <p className="text-xs text-slate-400">
                          Nenhum jogador encontrado com esse prefixo.
                        </p>
                      )}
                      {effectiveSearchResults.map((player) => (
                        <div
                          key={player.userId}
                          className="flex items-center justify-between rounded-xl border border-slate-800 bg-[#111827] p-3"
                        >
                          <div className="flex items-center gap-2.5">
                            <Image
                              src={resolveAvatarPath(player.profileIconId)}
                              alt={player.playerName}
                              width={32}
                              height={32}
                              className="rounded-lg"
                            />
                            <Link
                              href={`/u/${encodeURIComponent(player.playerName)}`}
                              onClick={() => setActiveDrawer("none")}
                              className="text-sm font-bold hover:text-sky-400"
                            >
                              {player.playerName}
                            </Link>
                          </div>
                          <button
                            type="button"
                            onClick={() =>
                              void handleFriendAction(
                                "/api/platform/friends/requests",
                                "POST",
                                { targetUserId: player.userId },
                                `Solicitação enviada para ${player.playerName}`,
                              )
                            }
                            className="rounded-lg bg-orange-500 px-3 py-1.5 text-xs font-bold text-slate-950"
                          >
                            + Adicionar
                          </button>
                        </div>
                      ))}
                    </div>
                  )}

                  {friendsTab === "requests" && (
                    <div className="space-y-4">
                      <div>
                        <p className="mb-2 text-[11px] font-bold text-sky-400">RECEBIDAS</p>
                        {incomingRequests.length === 0 ? (
                          <p className="text-xs text-slate-400">Nenhuma solicitação pendente.</p>
                        ) : (
                          incomingRequests.map((req) => (
                            <div
                              key={req.requestId}
                              className="mb-2 flex items-center justify-between rounded-xl border border-slate-800 bg-[#111827] p-3"
                            >
                              <span className="text-sm font-bold">{req.playerName}</span>
                              <div className="flex gap-1.5">
                                <button
                                  type="button"
                                  onClick={() =>
                                    void handleFriendAction(
                                      `/api/platform/friends/requests/${encodeURIComponent(req.requestId)}/accept`,
                                      "POST",
                                      undefined,
                                      `${req.playerName} agora é seu amigo!`,
                                    )
                                  }
                                  className="rounded-lg bg-emerald-400 px-2.5 py-1 text-xs font-bold text-slate-950"
                                >
                                  Aceitar
                                </button>
                                <button
                                  type="button"
                                  onClick={() =>
                                    void handleFriendAction(
                                      `/api/platform/friends/requests/${encodeURIComponent(req.requestId)}/decline`,
                                      "POST",
                                    )
                                  }
                                  className="rounded-lg border border-slate-700 px-2.5 py-1 text-xs text-slate-300"
                                >
                                  Recusar
                                </button>
                              </div>
                            </div>
                          ))
                        )}
                      </div>
                      <div>
                        <p className="mb-2 text-[11px] font-bold text-slate-400">ENVIADAS</p>
                        {outgoingRequests.length === 0 ? (
                          <p className="text-xs text-slate-400">Nenhuma solicitação enviada.</p>
                        ) : (
                          outgoingRequests.map((req) => (
                            <div
                              key={req.requestId}
                              className="mb-2 flex items-center justify-between rounded-xl border border-slate-800 bg-[#111827] p-3"
                            >
                              <span className="text-sm font-semibold">{req.playerName}</span>
                              <button
                                type="button"
                                onClick={() =>
                                  void handleFriendAction(
                                    `/api/platform/friends/requests/${encodeURIComponent(req.requestId)}`,
                                    "DELETE",
                                    undefined,
                                    "Pedido cancelado",
                                  )
                                }
                                className="rounded-lg border border-slate-700 px-2.5 py-1 text-xs text-slate-300"
                              >
                                Cancelar
                              </button>
                            </div>
                          ))
                        )}
                      </div>
                    </div>
                  )}

                  {friendsTab === "blocked" &&
                    (blockedPlayers.length === 0 ? (
                      <p className="text-xs text-slate-400">Nenhum jogador bloqueado.</p>
                    ) : (
                      blockedPlayers.map((blocked) => (
                        <div
                          key={blocked.userId}
                          className="flex items-center justify-between rounded-xl border border-slate-800 bg-[#111827] p-3"
                        >
                          <span className="text-sm font-semibold">{blocked.playerName}</span>
                          <button
                            type="button"
                            onClick={() =>
                              void handleFriendAction(
                                `/api/platform/friends/blocks/${encodeURIComponent(blocked.userId)}`,
                                "DELETE",
                                undefined,
                                `${blocked.playerName} desbloqueado`,
                              )
                            }
                            className="rounded-lg border border-slate-700 px-3 py-1 text-xs text-sky-400"
                          >
                            Desbloquear
                          </button>
                        </div>
                      ))
                    ))}
                </div>
              </div>
            )}
          </>
        )}
      </aside>
    </div>
  );
}
