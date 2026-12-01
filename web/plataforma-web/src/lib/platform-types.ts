export type ProfileVisibilityScope = "Public" | "FriendsOnly" | "Private";
export type FriendRequestPolicy = "Everyone" | "Nobody";

export interface CurrentUser {
  userId: string;
  email: string;
  playerName?: string | null;
  isAdmin?: boolean;
}

export interface PlayerProfile {
  userId: string;
  playerName: string | null;
  profileIconId: number;
  bio?: string | null;
  bannerThemeId: number;
  platformLevel: number;
  platformExperience: number;
  profileVisibility: ProfileVisibilityScope;
  libraryVisibility: ProfileVisibilityScope;
  inventoryVisibility: ProfileVisibilityScope;
  friendRequestPolicy: FriendRequestPolicy;
  preferredLanguage: string;
}

export interface PublicPlayerGameSummary {
  slug: string;
  title: string;
  iconUrl: string | null;
  totalPlaytimeSeconds: number;
  level: number;
}

export interface PublicPlayerProfile {
  userId: string;
  playerName: string;
  profileIconId: number;
  bannerThemeId: number;
  platformLevel: number;
  platformExperience: number;
  isOnline: boolean;
  isFriend: boolean;
  hasPendingRequest: boolean;
  isBlocked: boolean;
  canSendFriendRequest: boolean;
  isPrivateProfile: boolean;
  bio: string | null;
  games: PublicPlayerGameSummary[];
}

export interface SessionInfo {
  familyId: string;
  clientPlatform: string;
  deviceName: string | null;
  createdAtUtc: string;
  lastUsedAtUtc: string | null;
  expiresAtUtc: string;
}

export interface PlayerSearchResult {
  userId: string;
  playerName: string;
  profileIconId: number;
}

export interface FriendItem {
  userId: string;
  playerName: string;
  friendsSinceUtc: string;
  profileIconId: number;
  isOnline: boolean;
  unreadCount: number;
}

export interface FriendRequestItem {
  requestId: string;
  userId: string;
  playerName: string;
  status: "Pending" | "Accepted";
  createdAtUtc: string;
  profileIconId: number;
}

export interface BlockedPlayerItem {
  userId: string;
  playerName: string;
  blockedAtUtc: string;
}

export interface ChatMessageItem {
  messageId: string;
  senderUserId: string;
  recipientUserId: string;
  content: string;
  createdAtUtc: string;
  readAtUtc?: string | null;
}

export interface ChatHistoryResponse {
  messages: ChatMessageItem[];
  page: number;
  pageSize: number;
  hasMore: boolean;
}

export interface ChatConversationSummary {
  friendUserId: string;
  playerName: string;
  profileIconId: number;
  isOnline: boolean;
  lastMessageContent: string | null;
  lastMessageSenderUserId: string | null;
  lastMessageAtUtc: string | null;
  unreadCount: number;
}

export interface StudioSummary {
  studioId: string;
  name: string;
  slug: string;
  logoUrl: string | null;
  isVerified: boolean;
}

export interface StoreGameCard {
  slug: string;
  title: string;
  tagline: string | null;
  category: string;
  priceCents: number;
  discountPercent: number;
  iconUrl: string | null;
  bannerUrl: string | null;
  supportsWebGl: boolean;
  supportsWindows: boolean;
  supportsMobile: boolean;
  isFeatured: boolean;
  studio: StudioSummary | null;
  isOwned: boolean;
  isWishlisted: boolean;
}

export interface StoreGameDetail {
  slug: string;
  title: string;
  tagline: string | null;
  description: string | null;
  category: string;
  priceCents: number;
  discountPercent: number;
  iconUrl: string | null;
  bannerUrl: string | null;
  trailerUrl: string | null;
  screenshotsJson: string | null;
  minRequirementsJson: string | null;
  recRequirementsJson: string | null;
  latestVersion: string | null;
  changelogJson: string | null;
  releaseDateUtc: string | null;
  supportsWebGl: boolean;
  supportsWindows: boolean;
  supportsMobile: boolean;
  isOwned: boolean;
  isWishlisted: boolean;
  isFavorite: boolean;
  webGlBuildAvailable: boolean;
  windowsBuildAvailable: boolean;
  studio: StudioSummary | null;
}

export interface StudioDetail {
  studioId: string;
  name: string;
  slug: string;
  description: string | null;
  logoUrl: string | null;
  bannerUrl: string | null;
  websiteUrl: string | null;
  isVerified: boolean;
  followerCount: number;
  isFollowing: boolean;
  games: StoreGameCard[];
}

export interface WishlistItem {
  slug: string;
  title: string;
  tagline: string | null;
  iconUrl: string | null;
  priceCents: number;
  discountPercent: number;
  notifyOnDiscount: boolean;
  supportsWebGl: boolean;
  addedAtUtc: string;
}

export interface GameLibraryItem {
  slug: string;
  title: string;
  description: string | null;
  isOwned: boolean;
  grantedAtUtc: string | null;
  windowsBuildAvailable: boolean;
  webGlBuildAvailable: boolean;
  launcherDownloadAvailable: boolean;
  isFavorite: boolean;
  lastLaunchedPlatform: string | null;
  iconUrl: string | null;
  latestVersion: string | null;
  studioName: string | null;
  studioSlug: string | null;
}

export interface PlatformAchievementItem {
  code: string;
  name: string;
  description: string | null;
  badgeIconKey: string;
  points: number;
  targetProgress: number;
  progressCurrent: number;
  completedAtUtc: string | null;
}

export interface NotificationItem {
  id: string;
  type:
    | "System"
    | "FriendRequest"
    | "FriendAccepted"
    | "DirectMessage"
    | "WishlistDiscount"
    | "AchievementUnlocked";
  title: string;
  body: string;
  actionPath: string | null;
  isRead: boolean;
  createdAtUtc: string;
}

export interface NotificationFeed {
  unreadCount: number;
  items: NotificationItem[];
}

export interface CartItem {
  id: string;
  slug: string;
  title: string;
  priceCents: number;
  discountPercent: number;
  subtitle: string;
}

export interface MarketItemPreview {
  id: string;
  name: string;
  gameTitle: string;
  rarity: string;
  priceCents: number;
  change7dPercent: number;
  ownedCount: number;
}
