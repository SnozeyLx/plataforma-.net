export interface AvatarDefinition {
  id: number;
  slug: string;
  name: string;
  inspiration: string;
  accentHex: string;
  src: string;
}

export const AVATAR_CATALOG: readonly AvatarDefinition[] = [
  {
    id: 1,
    slug: "bloo",
    name: "Bloo Cobalt",
    inspiration: "Bloo",
    accentHex: "#38BDF8",
    src: "/profile-icons/avatar-1.webp",
  },
  {
    id: 2,
    slug: "mac",
    name: "Mac Ignition",
    inspiration: "Mac",
    accentHex: "#F97316",
    src: "/profile-icons/avatar-2.webp",
  },
  {
    id: 3,
    slug: "eduardo",
    name: "Eduardo Violet",
    inspiration: "Eduardo",
    accentHex: "#A855F7",
    src: "/profile-icons/avatar-3.webp",
  },
  {
    id: 4,
    slug: "wilt",
    name: "Wilt Crimson",
    inspiration: "Wilt",
    accentHex: "#EF4444",
    src: "/profile-icons/avatar-4.webp",
  },
  {
    id: 5,
    slug: "coco",
    name: "Coco Aero",
    inspiration: "Coco",
    accentHex: "#FBBF24",
    src: "/profile-icons/avatar-5.webp",
  },
  {
    id: 6,
    slug: "frankie",
    name: "Frankie Foster",
    inspiration: "Frankie",
    accentHex: "#10B981",
    src: "/profile-icons/avatar-6.webp",
  },
  {
    id: 7,
    slug: "madame-foster",
    name: "Madame Foster",
    inspiration: "Madame Foster",
    accentHex: "#84CC16",
    src: "/profile-icons/avatar-7.webp",
  },
  {
    id: 8,
    slug: "herriman",
    name: "Sr. Herriman",
    inspiration: "Sr. Herriman",
    accentHex: "#6366F1",
    src: "/profile-icons/avatar-8.webp",
  },
  {
    id: 9,
    slug: "queijo",
    name: "Queijo Solar",
    inspiration: "Queijo",
    accentHex: "#FACC15",
    src: "/profile-icons/avatar-9.webp",
  },
  {
    id: 10,
    slug: "duquesa",
    name: "Duquesa Prism",
    inspiration: "Duquesa",
    accentHex: "#EC4899",
    src: "/profile-icons/avatar-10.webp",
  },
  {
    id: 11,
    slug: "jackie",
    name: "Jackie Zen",
    inspiration: "Jackie Khones",
    accentHex: "#22C55E",
    src: "/profile-icons/avatar-11.webp",
  },
  {
    id: 12,
    slug: "goo",
    name: "Goo Starry",
    inspiration: "Goo",
    accentHex: "#0EA5E9",
    src: "/profile-icons/avatar-12.webp",
  },
  {
    id: 13,
    slug: "berry",
    name: "Berry Blush",
    inspiration: "Berry",
    accentHex: "#F472B6",
    src: "/profile-icons/avatar-13.webp",
  },
  {
    id: 14,
    slug: "bendy",
    name: "Bendy Ember",
    inspiration: "Bendy",
    accentHex: "#FB923C",
    src: "/profile-icons/avatar-14.webp",
  },
  {
    id: 15,
    slug: "terrence",
    name: "Terrence Edge",
    inspiration: "Terrence",
    accentHex: "#DC2626",
    src: "/profile-icons/avatar-15.webp",
  },
  {
    id: 16,
    slug: "world",
    name: "World Cosmic",
    inspiration: "World",
    accentHex: "#14B8A6",
    src: "/profile-icons/avatar-16.webp",
  },
] as const;

export function getAvatarDefinition(profileIconId?: number | null): AvatarDefinition {
  const safeId =
    typeof profileIconId === "number" &&
    profileIconId >= 1 &&
    profileIconId <= AVATAR_CATALOG.length
      ? profileIconId
      : 1;
  return AVATAR_CATALOG[safeId - 1];
}
