"use client";

import Image from "next/image";
import Link from "next/link";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { usePlatform } from "@/components/platform-provider";
import { apiFetch, resolveAvatarPath } from "@/lib/platform-api";
import type { ChatHistoryResponse, ChatMessageItem } from "@/lib/platform-types";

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

export default function ChatPage() {
  const {
    user,
    loadingAuth,
    friends,
    conversations,
    activeChatFriendId,
    setActiveChatFriendId,
    setActiveDrawer,
    openModal,
    refreshSocialData,
    chatConnection,
    chatConnectionStatus,
    registerIncomingMessageListener,
    pushToast,
  } = usePlatform();

  const [filterText, setFilterText] = useState("");
  const [unreadOnly, setUnreadOnly] = useState(false);
  const [messages, setMessages] = useState<ChatMessageItem[]>([]);
  const [page, setPage] = useState(1);
  const [hasMore, setHasMore] = useState(false);
  const [loadingHistory, setLoadingHistory] = useState(false);
  const [draft, setDraft] = useState("");
  const [sending, setSending] = useState(false);
  const endRef = useRef<HTMLDivElement | null>(null);

  useEffect(() => {
    if (!activeChatFriendId && friends.length > 0) {
      setActiveChatFriendId(friends[0].userId);
    }
  }, [activeChatFriendId, friends, setActiveChatFriendId]);

  const selectedFriend = useMemo(
    () => friends.find((f) => f.userId === activeChatFriendId) ?? null,
    [activeChatFriendId, friends],
  );

  const visibleConversations = useMemo(() => {
    const q = filterText.trim().toLowerCase();
    return conversations.filter((c) => {
      if (unreadOnly && c.unreadCount === 0) return false;
      if (q && !c.playerName.toLowerCase().includes(q)) return false;
      return true;
    });
  }, [conversations, filterText, unreadOnly]);

  const loadOlderHistory = useCallback(
    async (friendUserId: string, targetPage: number) => {
      setLoadingHistory(true);
      try {
        const res = await apiFetch<ChatHistoryResponse>(
          `/api/platform/chat/conversations/${encodeURIComponent(friendUserId)}/messages?page=${targetPage}&pageSize=40`,
        );
        setPage(res.page);
        setHasMore(res.hasMore);
        setMessages((cur) => mergeMessages(res.messages, cur));
      } catch (err) {
        pushToast({
          title: "Erro ao carregar histórico",
          body: err instanceof Error ? err.message : undefined,
          tone: "error",
        });
      } finally {
        setLoadingHistory(false);
      }
    },
    [pushToast],
  );

  useEffect(() => {
    if (!user || !activeChatFriendId) return;
    let active = true;
    void apiFetch<ChatHistoryResponse>(
      `/api/platform/chat/conversations/${encodeURIComponent(activeChatFriendId)}/messages?page=1&pageSize=40`,
    )
      .then((res) => {
        if (!active) return;
        setPage(res.page);
        setHasMore(res.hasMore);
        setMessages(mergeMessages([], res.messages));
      })
      .catch(() => {});

    void apiFetch(
      `/api/platform/chat/conversations/${encodeURIComponent(activeChatFriendId)}/read`,
      { method: "POST" },
    )
      .then(() => refreshSocialData())
      .catch(() => {});

    if (chatConnection && chatConnectionStatus === "connected") {
      void chatConnection.invoke("JoinConversation", activeChatFriendId).catch(() => {});
    }

    const unsub = registerIncomingMessageListener((message) => {
      if (
        message.senderUserId === activeChatFriendId ||
        message.recipientUserId === activeChatFriendId
      ) {
        setMessages((cur) => mergeMessages(cur, [message]));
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

  async function handleSend() {
    if (!activeChatFriendId || !draft.trim() || sending) return;
    if (!chatConnection || chatConnectionStatus !== "connected") {
      pushToast({
        title: "Chat reconectando",
        body: "Aguarde a conexão restabelecer para enviar.",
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

  if (loadingAuth) {
    return <div className="py-12 text-sm text-slate-400">Carregando chat…</div>;
  }

  if (!user) {
    return (
      <div className="mx-auto max-w-xl rounded-3xl border border-slate-800 bg-[#111827] p-8 text-center">
        <h1 className="font-display text-2xl font-extrabold text-white">Chat de Amigos 1:1</h1>
        <p className="mt-2 text-sm text-slate-400">
          Faça login para conversar com amigos confirmados e gerenciar solicitações.
        </p>
        <Link
          href="/entrar"
          className="mt-5 inline-block rounded-xl bg-orange-500 px-6 py-2.5 text-sm font-extrabold text-slate-950"
        >
          Entrar Agora
        </Link>
      </div>
    );
  }

  return (
    <div className="overflow-hidden rounded-3xl border border-slate-800 bg-[#111827] shadow-2xl">
      <div className="flex flex-wrap items-center justify-between gap-3 border-b border-slate-800 bg-[#0D1321] px-5 py-3.5">
        <div className="flex items-center gap-3">
          <h1 className="font-display text-xl font-extrabold text-white">
            Chat de Amigos 1:1
          </h1>
          <span
            className={`text-xs font-bold ${
              chatConnectionStatus === "connected" ? "text-emerald-400" : "text-amber-300"
            }`}
          >
            {chatConnectionStatus === "connected"
              ? "● Conectado em tempo real"
              : chatConnectionStatus === "reconnecting"
                ? "● Reconectando…"
                : "○ Desconectado"}
          </span>
        </div>
        <button
          type="button"
          onClick={() => {
            setActiveChatFriendId(null);
            setActiveDrawer("friends");
          }}
          className="rounded-xl border border-slate-700 bg-[#162033] px-3.5 py-2 text-xs font-bold text-sky-300 hover:border-sky-400"
        >
          Gerenciar Amigos (4 Abas)
        </button>
      </div>

      <div className="grid min-h-[540px] md:grid-cols-[320px_1fr]">
        {/* SIDEBAR CONVERSAS */}
        <aside className="flex flex-col border-b border-slate-800 bg-[#0F172A] p-3 md:border-b-0 md:border-r">
          <input
            type="search"
            value={filterText}
            onChange={(e) => setFilterText(e.target.value)}
            placeholder="Filtrar conversas…"
            className="rounded-xl border border-slate-700 bg-[#162033] px-3 py-2 text-xs text-white outline-none focus:border-sky-400"
          />
          <div className="my-2.5 flex gap-1.5 text-[11px] font-bold">
            <button
              type="button"
              onClick={() => setUnreadOnly(false)}
              className={`flex-1 rounded-lg py-1.5 ${
                !unreadOnly ? "bg-[#162033] text-sky-400 border border-sky-400/50" : "text-slate-400"
              }`}
            >
              Todas ({conversations.length})
            </button>
            <button
              type="button"
              onClick={() => setUnreadOnly(true)}
              className={`flex-1 rounded-lg py-1.5 ${
                unreadOnly ? "bg-[#162033] text-sky-400 border border-sky-400/50" : "text-slate-400"
              }`}
            >
              Não lidas
            </button>
          </div>

          <div className="flex-1 space-y-1.5 overflow-y-auto">
            {visibleConversations.length === 0 ? (
              <p className="p-3 text-center text-xs text-slate-400">
                Nenhuma conversa encontrada.
              </p>
            ) : (
              visibleConversations.map((conv) => (
                <button
                  key={conv.friendUserId}
                  type="button"
                  onClick={() => setActiveChatFriendId(conv.friendUserId)}
                  className={`flex w-full items-center gap-2.5 rounded-xl border p-2.5 text-left transition ${
                    activeChatFriendId === conv.friendUserId
                      ? "border-sky-400 bg-[#162033]"
                      : "border-transparent bg-[#111827] hover:border-slate-700"
                  }`}
                >
                  <Image
                    src={resolveAvatarPath(conv.profileIconId)}
                    alt={conv.playerName}
                    width={36}
                    height={36}
                    className="rounded-lg"
                  />
                  <div className="min-w-0 flex-1">
                    <div className="flex items-center justify-between gap-2">
                      <b className="truncate text-xs text-white">{conv.playerName}</b>
                      {conv.unreadCount > 0 && (
                        <span className="rounded-full bg-orange-500 px-1.5 py-0.5 text-[10px] font-extrabold text-slate-950">
                          {conv.unreadCount}
                        </span>
                      )}
                    </div>
                    <p className="truncate text-[11px] text-slate-400">
                      {conv.lastMessageContent ?? (conv.isOnline ? "● Online" : "Offline")}
                    </p>
                  </div>
                </button>
              ))
            )}
          </div>

          <div className="mt-3 rounded-xl border border-sky-500/30 bg-sky-950/30 p-3 text-[11px] text-sky-200">
            Convites para partidas acontecem apenas <b>dentro do próprio jogo</b>.
          </div>
        </aside>

        {/* ÁREA DE MENSAGENS */}
        <section className="flex min-h-[480px] flex-col bg-[#0A0E17]">
          {selectedFriend ? (
            <>
              <div className="flex flex-wrap items-center justify-between gap-3 border-b border-slate-800 bg-[#111827] px-5 py-3">
                <div className="flex items-center gap-3">
                  <Image
                    src={resolveAvatarPath(selectedFriend.profileIconId)}
                    alt={selectedFriend.playerName}
                    width={36}
                    height={36}
                    className="rounded-lg"
                  />
                  <div>
                    <b className="text-sm text-white">{selectedFriend.playerName}</b>
                    <span className="block text-[11px] text-slate-400">
                      {selectedFriend.isOnline ? "● Online agora" : "○ Offline"}
                    </span>
                  </div>
                </div>
                <div className="flex gap-2 text-xs font-bold">
                  <Link
                    href={`/u/${encodeURIComponent(selectedFriend.playerName)}`}
                    className="rounded-lg border border-slate-700 bg-[#162033] px-3 py-1.5 text-slate-200"
                  >
                    Ver Perfil
                  </Link>
                  <button
                    type="button"
                    onClick={() =>
                      openModal({
                        kind: "confirm-remove-friend",
                        friend: {
                          userId: selectedFriend.userId,
                          playerName: selectedFriend.playerName,
                        },
                      })
                    }
                    className="rounded-lg border border-slate-700 px-3 py-1.5 text-amber-300"
                  >
                    Remover
                  </button>
                  <button
                    type="button"
                    onClick={() =>
                      openModal({
                        kind: "confirm-block",
                        player: {
                          userId: selectedFriend.userId,
                          playerName: selectedFriend.playerName,
                        },
                      })
                    }
                    className="rounded-lg border border-rose-800 px-3 py-1.5 text-rose-300"
                  >
                    Bloquear
                  </button>
                </div>
              </div>

              <div className="flex-1 space-y-3 overflow-y-auto p-5">
                {hasMore && (
                  <button
                    type="button"
                    disabled={loadingHistory}
                    onClick={() => void loadOlderHistory(selectedFriend.userId, page + 1)}
                    className="mx-auto block rounded-full border border-slate-700 bg-[#111827] px-4 py-1.5 text-xs text-sky-400"
                  >
                    ↑ Carregar mensagens anteriores
                  </button>
                )}
                {messages.map((msg) => {
                  const mine = msg.senderUserId === user.userId;
                  return (
                    <div
                      key={msg.messageId}
                      className={`max-w-lg rounded-2xl px-4 py-2.5 text-xs leading-relaxed ${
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
                })}
                <div ref={endRef} />
              </div>

              <div className="border-t border-slate-800 bg-[#111827] p-4">
                <div className="mb-1.5 flex justify-between text-[11px] text-slate-400">
                  <span>Enter envia</span>
                  <span className="font-mono-num">{draft.length} / 2000 caracteres</span>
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
                        void handleSend();
                      }
                    }}
                    placeholder={`Digite uma mensagem para ${selectedFriend.playerName}…`}
                    className="flex-1 rounded-xl border border-slate-700 bg-[#162033] px-4 py-2.5 text-sm text-white outline-none focus:border-sky-400"
                  />
                  <button
                    type="button"
                    disabled={sending || !draft.trim()}
                    onClick={() => void handleSend()}
                    className="rounded-xl bg-orange-500 px-5 py-2.5 text-sm font-extrabold text-slate-950 disabled:opacity-50"
                  >
                    Enviar
                  </button>
                </div>
              </div>
            </>
          ) : (
            <div className="flex flex-1 flex-col items-center justify-center p-8 text-center">
              <p className="text-sm font-semibold text-slate-300">
                Selecione um amigo à esquerda ou busque novos jogadores para conversar.
              </p>
            </div>
          )}
        </section>
      </div>
    </div>
  );
}
