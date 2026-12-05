"use client";

import {
  HttpTransportType,
  HubConnection,
  HubConnectionBuilder,
  LogLevel,
} from "@microsoft/signalr";
import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useRef,
  useState,
  type ReactNode,
} from "react";
import { apiFetch } from "@/lib/platform-api";
import type {
  BlockedPlayerItem,
  CartItem,
  ChatConversationSummary,
  ChatMessageItem,
  CurrentUser,
  FriendItem,
  FriendRequestItem,
  NotificationFeed,
  PlayerProfile,
  StoreGameCard,
  WishlistItem,
} from "@/lib/platform-types";

export type DrawerKind = "none" | "friends" | "cart" | "notifications";

export type ModalState =
  | { kind: "none" }
  | { kind: "avatar" }
  | { kind: "change-password" }
  | { kind: "sessions" }
  | { kind: "two-factor" }
  | { kind: "deactivate-account" }
  | { kind: "checkout"; gameSlug?: string }
  | {
      kind: "sell-item";
      /** id: inventory copy id; priceCents: the item's current reference value. */
      item: { id: string; name: string; gameTitle: string; priceCents: number };
    }
  | { kind: "wallet-deposit" }
  | { kind: "wallet-withdraw" }
  | { kind: "item-history"; slug: string; name: string }
  | { kind: "confirm-remove-friend"; friend: { userId: string; playerName: string } }
  | { kind: "confirm-block"; player: { userId: string; playerName: string } }
  | {
      kind: "patch-notes";
      title: string;
      version: string;
      changelogJson: string | null;
    }
  | { kind: "session-expired" };

export interface ToastItem {
  id: string;
  title: string;
  body?: string;
  tone?: "info" | "success" | "warning" | "error";
  actionHref?: string;
  actionLabel?: string;
}

interface PlatformContextValue {
  user: CurrentUser | null;
  profile: PlayerProfile | null;
  loadingAuth: boolean;
  apiOnline: boolean;
  friends: FriendItem[];
  incomingRequests: FriendRequestItem[];
  outgoingRequests: FriendRequestItem[];
  blockedPlayers: BlockedPlayerItem[];
  conversations: ChatConversationSummary[];
  unreadChatCount: number;
  notifications: NotificationFeed;
  wishlist: WishlistItem[];
  cart: CartItem[];
  activeDrawer: DrawerKind;
  modal: ModalState;
  activeChatFriendId: string | null;
  chatConnection: HubConnection | null;
  chatConnectionStatus: "offline" | "connecting" | "connected" | "reconnecting";
  toasts: ToastItem[];
  setActiveDrawer: (drawer: DrawerKind) => void;
  setActiveChatFriendId: (friendUserId: string | null) => void;
  openChatWithFriend: (friendUserId: string) => void;
  openModal: (nextModal: ModalState) => void;
  closeModal: () => void;
  pushToast: (toast: Omit<ToastItem, "id">) => void;
  dismissToast: (id: string) => void;
  refreshSession: () => Promise<void>;
  refreshSocialData: () => Promise<void>;
  refreshNotifications: () => Promise<void>;
  refreshWishlist: () => Promise<void>;
  logout: () => Promise<void>;
  addToCart: (item: CartItem) => void;
  removeFromCart: (id: string) => void;
  clearCart: () => void;
  toggleWishlist: (game: Pick<StoreGameCard, "slug" | "title">, currentlyWishlisted: boolean) => Promise<boolean>;
  markNotificationRead: (id: string) => Promise<void>;
  markAllNotificationsRead: () => Promise<void>;
  registerIncomingMessageListener: (
    listener: (message: ChatMessageItem) => void,
  ) => () => void;
}

const PlatformContext = createContext<PlatformContextValue | null>(null);

const CART_STORAGE_KEY = "onfire_cart_v1";

export function PlatformProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<CurrentUser | null>(null);
  const [profile, setProfile] = useState<PlayerProfile | null>(null);
  const [loadingAuth, setLoadingAuth] = useState(true);
  const [apiOnline, setApiOnline] = useState(true);

  const [friends, setFriends] = useState<FriendItem[]>([]);
  const [incomingRequests, setIncomingRequests] = useState<FriendRequestItem[]>([]);
  const [outgoingRequests, setOutgoingRequests] = useState<FriendRequestItem[]>([]);
  const [blockedPlayers, setBlockedPlayers] = useState<BlockedPlayerItem[]>([]);
  const [conversations, setConversations] = useState<ChatConversationSummary[]>([]);
  const [notifications, setNotifications] = useState<NotificationFeed>({
    unreadCount: 0,
    items: [],
  });
  const [wishlist, setWishlist] = useState<WishlistItem[]>([]);
  const [cart, setCart] = useState<CartItem[]>([]);

  const [activeDrawer, setActiveDrawer] = useState<DrawerKind>("none");
  const [modal, setModal] = useState<ModalState>({ kind: "none" });
  const [activeChatFriendId, setActiveChatFriendId] = useState<string | null>(null);
  const [chatConnection, setChatConnection] = useState<HubConnection | null>(null);
  const [chatConnectionStatus, setChatConnectionStatus] = useState<
    "offline" | "connecting" | "connected" | "reconnecting"
  >("offline");
  const [toasts, setToasts] = useState<ToastItem[]>([]);

  const messageListenersRef = useRef<Set<(message: ChatMessageItem) => void>>(new Set());
  const activeChatFriendIdRef = useRef<string | null>(null);

  useEffect(() => {
    activeChatFriendIdRef.current = activeChatFriendId;
  }, [activeChatFriendId]);

  const dismissToast = useCallback((id: string) => {
    setToasts((current) => current.filter((item) => item.id !== id));
  }, []);

  const pushToast = useCallback(
    (toast: Omit<ToastItem, "id">) => {
      const id = `${Date.now()}-${Math.random().toString(36).slice(2, 8)}`;
      setToasts((current) => [...current.slice(-3), { ...toast, id }]);
      setTimeout(() => {
        setToasts((current) => current.filter((item) => item.id !== id));
      }, 4500);
    },
    [],
  );

  useEffect(() => {
    let active = true;
    void Promise.resolve().then(() => {
      if (!active) return;
      try {
        const raw = window.localStorage.getItem(CART_STORAGE_KEY);
        if (raw) {
          const parsed = JSON.parse(raw) as CartItem[];
          if (Array.isArray(parsed)) {
            setCart(parsed);
            // Drop games that are no longer (or never were) in the published catalog, e.g. old demo entries,
            // so checkout never fails with "not found". Keep the cart as is if the catalog cannot be loaded.
            if (parsed.length > 0) {
              void apiFetch<StoreGameCard[]>("/api/platform/store/games")
                .then((published) => {
                  // The list is capped at 60 by the API; past that it may be partial, so do not filter.
                  if (!active || published.length >= 60) return;
                  const existing = new Set(published.map((game) => game.slug));
                  setCart((current) => current.filter((item) => existing.has(item.slug)));
                })
                .catch(() => {});
            }
          }
        }
      } catch {
        // Ignore storage failures cleanly.
      }
    });
    return () => {
      active = false;
    };
  }, []);

  useEffect(() => {
    try {
      window.localStorage.setItem(CART_STORAGE_KEY, JSON.stringify(cart));
    } catch {
      // Ignore storage failures cleanly.
    }
  }, [cart]);

  const refreshSocialData = useCallback(async () => {
    try {
      const [
        loadedFriends,
        loadedIncoming,
        loadedOutgoing,
        loadedBlocked,
        loadedConversations,
      ] = await Promise.all([
        apiFetch<FriendItem[]>("/api/platform/friends"),
        apiFetch<FriendRequestItem[]>("/api/platform/friends/requests/incoming"),
        apiFetch<FriendRequestItem[]>("/api/platform/friends/requests/outgoing"),
        apiFetch<BlockedPlayerItem[]>("/api/platform/friends/blocks"),
        apiFetch<ChatConversationSummary[]>("/api/platform/chat/conversations"),
      ]);
      setFriends(loadedFriends);
      setIncomingRequests(loadedIncoming);
      setOutgoingRequests(loadedOutgoing);
      setBlockedPlayers(loadedBlocked);
      setConversations(loadedConversations);
    } catch {
      // Keep current state when disconnected or unauthenticated.
    }
  }, []);

  const refreshNotifications = useCallback(async () => {
    try {
      const feed = await apiFetch<NotificationFeed>("/api/platform/notifications?limit=25");
      setNotifications(feed);
    } catch {
      // Keep current feed silently.
    }
  }, []);

  const refreshWishlist = useCallback(async () => {
    try {
      const items = await apiFetch<WishlistItem[]>("/api/platform/wishlist");
      setWishlist(items);
    } catch {
      // Ignore when unauthenticated.
    }
  }, []);

  const refreshSession = useCallback(async () => {
    setLoadingAuth(true);
    try {
      const healthRes = await fetch("/api/health", { cache: "no-store" });
      if (healthRes.ok) {
        const health = (await healthRes.json()) as { apiOnline?: boolean };
        setApiOnline(health.apiOnline !== false);
      }

      const meRes = await fetch("/api/auth/me", { cache: "no-store" });
      if (!meRes.ok) {
        setUser(null);
        setProfile(null);
        setFriends([]);
        setIncomingRequests([]);
        setOutgoingRequests([]);
        setBlockedPlayers([]);
        setConversations([]);
        setNotifications({ unreadCount: 0, items: [] });
        setWishlist([]);
        return;
      }

      const currentUser = (await meRes.json()) as CurrentUser;
      setUser(currentUser);

      const loadedProfile = await apiFetch<PlayerProfile>("/api/platform/profile");
      setProfile(loadedProfile);

      await Promise.all([refreshSocialData(), refreshNotifications(), refreshWishlist()]);
    } catch {
      setUser(null);
      setProfile(null);
    } finally {
      setLoadingAuth(false);
    }
  }, [refreshNotifications, refreshSocialData, refreshWishlist]);

  useEffect(() => {
    let cancelled = false;
    void Promise.resolve().then(() => {
      if (!cancelled) {
        void refreshSession();
      }
    });
    return () => {
      cancelled = true;
    };
  }, [refreshSession]);

  useEffect(() => {
    if (!user?.userId) {
      return;
    }

    let active = true;

    const hub = new HubConnectionBuilder()
      .withUrl("/api/platform/chat/hub", {
        transport: HttpTransportType.LongPolling,
      })
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Error)
      .build();

    hub.on("MessageReceived", (message: ChatMessageItem) => {
      messageListenersRef.current.forEach((listener) => listener(message));
      void refreshSocialData();
    });

    hub.on("UnreadMessageNotification", (message: ChatMessageItem) => {
      messageListenersRef.current.forEach((listener) => listener(message));
      void refreshSocialData();
      if (activeChatFriendIdRef.current !== message.senderUserId) {
        pushToast({
          title: "Nova mensagem no Chat",
          body: message.content.slice(0, 80),
          tone: "info",
        });
      }
    });

    hub.onreconnecting(() => {
      if (active) setChatConnectionStatus("reconnecting");
    });
    hub.onreconnected(() => {
      if (active) setChatConnectionStatus("connected");
    });
    hub.onclose(() => {
      if (active) setChatConnectionStatus("offline");
    });

    void hub
      .start()
      .then(() => {
        if (active) {
          setChatConnection(hub);
          setChatConnectionStatus("connected");
        }
      })
      .catch(() => {
        if (active) {
          setChatConnectionStatus("offline");
        }
      });

    return () => {
      active = false;
      void hub.stop();
    };
  }, [user?.userId, pushToast, refreshSocialData]);

  const logout = useCallback(async () => {
    try {
      await fetch("/api/auth/logout", { method: "POST" });
    } finally {
      setUser(null);
      setProfile(null);
      setActiveDrawer("none");
      setModal({ kind: "none" });
      await refreshSession();
      pushToast({ title: "Sessão encerrada", tone: "info" });
    }
  }, [pushToast, refreshSession]);

  const addToCart = useCallback(
    (item: CartItem) => {
      setCart((current) => {
        if (current.some((entry) => entry.slug === item.slug)) {
          return current;
        }
        return [...current, item];
      });
      pushToast({
        title: "Adicionado ao carrinho",
        body: item.title,
        tone: "success",
      });
      setActiveDrawer("cart");
    },
    [pushToast],
  );

  const removeFromCart = useCallback((id: string) => {
    setCart((current) => current.filter((item) => item.id !== id));
  }, []);

  const clearCart = useCallback(() => {
    setCart([]);
  }, []);

  const toggleWishlist = useCallback(
    async (
      game: Pick<StoreGameCard, "slug" | "title">,
      currentlyWishlisted: boolean,
    ): Promise<boolean> => {
      if (!user) {
        pushToast({
          title: "Entre na sua conta",
          body: "Faça login para salvar jogos na Lista de Desejos.",
          tone: "warning",
          actionHref: "/entrar",
          actionLabel: "Entrar",
        });
        return currentlyWishlisted;
      }

      try {
        if (currentlyWishlisted) {
          await apiFetch<void>(`/api/platform/wishlist/${encodeURIComponent(game.slug)}`, {
            method: "DELETE",
          });
          await refreshWishlist();
          pushToast({ title: "Removido da Lista de Desejos", body: game.title, tone: "info" });
          return false;
        }

        await apiFetch<void>(`/api/platform/wishlist/${encodeURIComponent(game.slug)}`, {
          method: "POST",
        });
        await refreshWishlist();
        pushToast({
          title: "Salvo na Lista de Desejos",
          body: `${game.title} — avisaremos quando entrar em oferta.`,
          tone: "success",
        });
        return true;
      } catch (err) {
        pushToast({
          title: "Não foi possível atualizar a Lista de Desejos",
          body: err instanceof Error ? err.message : undefined,
          tone: "error",
        });
        return currentlyWishlisted;
      }
    },
    [pushToast, refreshWishlist, user],
  );

  const markNotificationRead = useCallback(
    async (id: string) => {
      try {
        await apiFetch<void>(`/api/platform/notifications/${encodeURIComponent(id)}/read`, {
          method: "POST",
        });
        await refreshNotifications();
      } catch {
        // Ignore transient failure.
      }
    },
    [refreshNotifications],
  );

  const markAllNotificationsRead = useCallback(async () => {
    try {
      await apiFetch<unknown>("/api/platform/notifications/read-all", { method: "POST" });
      await refreshNotifications();
    } catch {
      // Ignore transient failure.
    }
  }, [refreshNotifications]);

  const openChatWithFriend = useCallback((friendUserId: string) => {
    setActiveChatFriendId(friendUserId);
    setActiveDrawer("friends");
  }, []);

  const openModal = useCallback((nextModal: ModalState) => {
    setActiveDrawer("none");
    setModal(nextModal);
  }, []);

  const closeModal = useCallback(() => {
    setModal({ kind: "none" });
  }, []);

  const registerIncomingMessageListener = useCallback(
    (listener: (message: ChatMessageItem) => void) => {
      messageListenersRef.current.add(listener);
      return () => {
        messageListenersRef.current.delete(listener);
      };
    },
    [],
  );

  const unreadChatCount = useMemo(
    () => conversations.reduce((sum, item) => sum + item.unreadCount, 0),
    [conversations],
  );

  const value = useMemo<PlatformContextValue>(
    () => ({
      user,
      profile,
      loadingAuth,
      apiOnline,
      friends,
      incomingRequests,
      outgoingRequests,
      blockedPlayers,
      conversations,
      unreadChatCount,
      notifications,
      wishlist,
      cart,
      activeDrawer,
      modal,
      activeChatFriendId,
      chatConnection: user?.userId ? chatConnection : null,
      chatConnectionStatus: user?.userId ? chatConnectionStatus : "offline",
      toasts,
      setActiveDrawer,
      setActiveChatFriendId,
      openChatWithFriend,
      openModal,
      closeModal,
      pushToast,
      dismissToast,
      refreshSession,
      refreshSocialData,
      refreshNotifications,
      refreshWishlist,
      logout,
      addToCart,
      removeFromCart,
      clearCart,
      toggleWishlist,
      markNotificationRead,
      markAllNotificationsRead,
      registerIncomingMessageListener,
    }),
    [
      user,
      profile,
      loadingAuth,
      apiOnline,
      friends,
      incomingRequests,
      outgoingRequests,
      blockedPlayers,
      conversations,
      unreadChatCount,
      notifications,
      wishlist,
      cart,
      activeDrawer,
      modal,
      activeChatFriendId,
      chatConnection,
      chatConnectionStatus,
      toasts,
      openChatWithFriend,
      openModal,
      closeModal,
      pushToast,
      dismissToast,
      refreshSession,
      refreshSocialData,
      refreshNotifications,
      refreshWishlist,
      logout,
      addToCart,
      removeFromCart,
      clearCart,
      toggleWishlist,
      markNotificationRead,
      markAllNotificationsRead,
      registerIncomingMessageListener,
    ],
  );

  return <PlatformContext.Provider value={value}>{children}</PlatformContext.Provider>;
}

export function usePlatform(): PlatformContextValue {
  const ctx = useContext(PlatformContext);
  if (!ctx) {
    throw new Error("usePlatform deve ser usado dentro de PlatformProvider.");
  }
  return ctx;
}
