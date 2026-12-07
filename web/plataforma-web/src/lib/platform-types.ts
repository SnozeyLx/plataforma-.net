export type ProfileVisibilityScope = "Public" | "FriendsOnly" | "Private";
export type FriendRequestPolicy = "Everyone" | "Nobody";

export interface CurrentUser {
  userId: string;
  email: string;
  playerName?: string | null;
  isAdmin?: boolean;
  isStudioMember?: boolean;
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
  /** Editorial page content edited by the studio (JSON of StorePageContent); null = defaults. */
  storePageJson?: string | null;
}

/** One "Modos de jogo" card. */
export interface StorePageMode {
  icon?: string | null;
  title?: string | null;
  text?: string | null;
}

/** Editorial content of the game page, edited in the studio dashboard. All fields optional. */
export interface StorePageContent {
  badge?: string | null;
  headline?: string | null;
  mediaLabel?: string | null;
  mediaUrl?: string | null;
  modes?: StorePageMode[] | null;
  highlights?: string[] | null;
  tags?: string[] | null;
  ageRating?: string | null;
  languages?: string | null;
  players?: string | null;
  downloadSizeWeb?: string | null;
  downloadSizePc?: string | null;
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
  lastPlayedAtUtc: string | null;
  totalPlaytimeSeconds: number;
}

export interface GameReviewSummary {
  totalReviews: number;
  positiveReviews: number;
  positivePercent: number;
  label: string;
}

export interface GameReview {
  reviewId: string;
  playerName: string;
  profileIconId: number;
  isRecommended: boolean;
  body: string;
  playtimeSeconds: number;
  createdAtUtc: string;
  updatedAtUtc: string;
  isOwn: boolean;
  /** "webgl" | "windows" | null: where the author last played. */
  playedOn?: string | null;
  authorReviewCount?: number;
  helpfulCount?: number;
  funnyCount?: number;
  /** true = útil, false = não útil, null = sem voto. */
  viewerHelpful?: boolean | null;
  viewerFunny?: boolean;
}

export type GameReviewSort = "helpful" | "recent";
export type GameReviewPlatform = "all" | "webgl" | "windows";

export interface GameReviewPage {
  summary: GameReviewSummary;
  recentSummary?: GameReviewSummary | null;
  webGlSummary?: GameReviewSummary | null;
  windowsSummary?: GameReviewSummary | null;
  canReview: boolean;
  viewerReview: GameReview | null;
  items: GameReview[];
  nextCursor: string | null;
}

export interface GameComment {
  commentId: string;
  playerName: string;
  profileIconId: number;
  body: string;
  authorOwnsGame: boolean;
  createdAtUtc: string;
  canDelete: boolean;
  /** Author is a member of the game's studio (shows the PRODUTORA badge). */
  isStudioPost?: boolean;
}

export interface GameCommentPage {
  totalComments: number;
  items: GameComment[];
  nextCursor: string | null;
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
  globalUnlockPercent?: number;
}

export interface GameAchievementItem {
  code: string;
  name: string;
  description: string | null;
  points: number;
  targetProgress: number;
  progressCurrent: number;
  completedAtUtc: string | null;
  globalUnlockPercent: number;
}

export interface GameAchievementGroup {
  gameId: string;
  slug: string;
  name: string;
  iconUrl: string | null;
  bannerUrl: string | null;
  totalCount: number;
  unlockedCount: number;
  achievements: GameAchievementItem[];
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

// ---------- Wallet & item market (API: /wallet, /items, /inventory, /market) ----------

export interface WalletLimits {
  pixAvailable: boolean;
  minDepositCents: number;
  maxDepositCents: number;
  withdrawalsEnabled: boolean;
  withdrawalsRequireApproval: boolean;
  /**
   * "Manual": Pix paid by hand in the Woovi panel and marked as paid here;
   * "WooviPanel": payment created at Woovi and approved in the Woovi panel;
   * "Woovi": sent at once through the Woovi payments API.
   */
  payoutMode: "Manual" | "WooviPanel" | "Woovi";
  minWithdrawalCents: number;
  maxWithdrawalCents: number;
  dailyWithdrawalLimitCents: number;
  marketFeePercent: number;
  listingMinPercentOfReference: number;
  listingMaxPercentOfReference: number;
  /** Withdrawals need 2FA on and the current authenticator code. */
  withdrawalsRequireTwoFactor: boolean;
}

export interface WalletSummary {
  balanceCents: number;
  inventoryValueCents: number;
  inventoryItemCount: number;
  pendingWithdrawalCents: number;
  limits: WalletLimits;
}

export type WalletTransactionType =
  | "Deposit"
  | "Withdrawal"
  | "WithdrawalReversal"
  | "GamePurchase"
  | "ItemPurchase"
  | "MarketPurchase"
  | "MarketSale"
  | "DepositRefund"
  | "Adjustment";

export interface WalletTransaction {
  transactionId: string;
  type: WalletTransactionType;
  amountCents: number;
  balanceAfterCents: number;
  feeCents: number;
  description: string;
  createdAtUtc: string;
}

/** Pix data, only present while the charge awaits payment. */
export interface PixCharge {
  brCode: string;
  qrCodeImageUrl: string | null;
  paymentLinkUrl: string | null;
}

export type WalletDepositStatus =
  | "Pending"
  | "Completed"
  | "Expired"
  | "Failed"
  | "Refunded"
  | "RequiresReview";

export interface WalletDeposit {
  depositId: string;
  status: WalletDepositStatus;
  amountCents: number;
  createdAtUtc: string;
  expiresAtUtc: string | null;
  completedAtUtc: string | null;
  pix: PixCharge | null;
}

export type WalletWithdrawalStatus =
  | "PendingApproval"
  | "Processing"
  | "Completed"
  | "Failed"
  | "Rejected"
  | "RequiresReview";

export type PixKeyType = "CPF" | "CNPJ" | "EMAIL" | "PHONE" | "RANDOM";

export interface WalletWithdrawal {
  withdrawalId: string;
  status: WalletWithdrawalStatus;
  amountCents: number;
  pixKeyMasked: string;
  pixKeyType: PixKeyType;
  failureReason: string | null;
  createdAtUtc: string;
  completedAtUtc: string | null;
}

/** Withdrawal as shown to administrators (full Pix key and fraud-review context). */
export interface AdminWithdrawal {
  withdrawalId: string;
  userId: string;
  playerName: string | null;
  email: string | null;
  status: WalletWithdrawalStatus;
  amountCents: number;
  pixKey: string;
  pixKeyType: PixKeyType;
  currentBalanceCents: number;
  depositedLast30DaysCents: number;
  marketSalesLast30DaysCents: number;
  failureReason: string | null;
  createdAtUtc: string;
}

/** Cosmetic = unique item; Chip = Poker Party chip (fungible, face value in units). */
export type GameItemKind = "Cosmetic" | "Chip" | "Character" | "Victory" | "Outfit" | "TableAnimation";

export interface GameItem {
  slug: string;
  name: string;
  description: string | null;
  rarity: string;
  imageUrl: string | null;
  gameSlug: string;
  gameTitle: string;
  /** Launch price charged by the store. */
  referencePriceCents: number;
  /** Quote: median of recent player sales, or the launch price before any sale. */
  currentPriceCents: number;
  hasMarketQuote: boolean;
  change7dPercent: number;
  /** Store edition size (null = unlimited). */
  maxSupply: number | null;
  remainingInStore: number | null;
  lastSalePriceCents: number | null;
  salesInWindow: number;
  /** Whether the store sells it right now (not sold out). */
  isSoldInStore: boolean;
  isTradable: boolean;
  lowestListingCents: number | null;
  activeListingCount: number;
  ownedCount: number;
  kind?: GameItemKind;
  faceValue?: number | null;
}

export interface ItemPricePoint {
  priceCents: number;
  reason: string;
  recordedAtUtc: string;
}

export interface GameItemHistory {
  item: GameItem;
  history: ItemPricePoint[];
}

export interface InventoryItem {
  inventoryItemId: string;
  itemSlug: string;
  itemName: string;
  rarity: string;
  imageUrl: string | null;
  gameTitle: string;
  currentValueCents: number;
  change7dPercent: number;
  acquiredPriceCents: number;
  acquisitionType: string;
  acquiredAtUtc: string;
  /** InPlay = chip brought to a Poker Party chip table (back when the player leaves). */
  status: "Owned" | "Listed" | "InPlay";
  isTradable: boolean;
  activeListingId: string | null;
  listingPriceCents: number | null;
  kind?: GameItemKind;
  faceValue?: number | null;
}

export interface Inventory {
  totalValueCents: number;
  itemCount: number;
  items: InventoryItem[];
}

export interface MarketListing {
  listingId: string;
  itemSlug: string;
  itemName: string;
  rarity: string;
  imageUrl: string | null;
  gameTitle: string;
  priceCents: number;
  /** Item quote when the listing was loaded. */
  currentPriceCents: number;
  feeCents: number;
  sellerNetCents: number;
  sellerName: string;
  isOwnListing: boolean;
  status: "Active" | "Sold" | "Cancelled";
  createdAtUtc: string;
}

/** Response of POST /store/checkout (free games, or paid games debited from the wallet). */
export interface StoreCheckoutResult {
  succeeded: boolean;
  paymentSkipped: boolean;
  totalCents: number;
  acquiredSlugs: string[];
  message: string;
}

export interface WalletPurchaseResult {
  item: InventoryItem;
  balanceCents: number;
  quantity?: number;
}

/** Response of POST /market/listings/buy-cheapest (several chips at once). */
export interface BulkMarketPurchaseResult {
  requested: number;
  bought: number;
  spentCents: number;
  balanceCents: number;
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

export interface StudioGameStats {
  sales30Days: number;
  salesTotal: number;
  owners: number;
  wishlists: number;
}

export interface StudioDashboardGame {
  slug: string;
  title: string;
  iconUrl: string | null;
  status: "Draft" | "Published" | "Archived";
  priceCents: number;
  discountPercent: number;
  discountStartsAtUtc: string | null;
  discountEndsAtUtc: string | null;
  activeDiscountPercent: number;
  effectivePriceCents: number;
  latestVersion: string | null;
  changelogJson: string | null;
  stats: StudioGameStats;
  reviews: GameReviewSummary;
}

export interface StudioMemberItem {
  userId: string;
  playerName: string;
  role: "Owner" | "Editor";
  addedAtUtc: string;
}

export interface StudioDashboardStudio {
  studioId: string;
  name: string;
  slug: string;
  role: "Owner" | "Editor" | "Admin";
  canManageMembers: boolean;
  games: StudioDashboardGame[];
  members: StudioMemberItem[];
}

export interface StudioDashboard {
  isAdmin: boolean;
  studios: StudioDashboardStudio[];
}

export interface GamePriceChangeItem {
  priceCents: number;
  discountPercent: number;
  discountStartsAtUtc: string | null;
  discountEndsAtUtc: string | null;
  changedBy: string;
  changedAtUtc: string;
}

export interface PublishGameUpdateResult {
  version: string;
  changelogJson: string;
  notifiedPlayers: number;
}
