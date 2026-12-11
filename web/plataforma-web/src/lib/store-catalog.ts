import type {
  MarketItemPreview,
  StoreGameCard,
  StoreGameDetail,
  StudioDetail,
} from "@/lib/platform-types";

export type GamePlatform = "webgl" | "pc" | "mobile";

export interface StoreProduct {
  id: string;
  title: string;
  description: string;
  price: number;
  image: string;
  category: string;
  gameTitle?: string;
  badge?: string;
}

export interface StoreGame extends StoreProduct {
  slug: string;
  developer: string;
  studioSlug: string;
  about: string;
  availablePlatforms: GamePlatform[];
  sandboxAccess?: boolean;
  discountPercent?: number;
  /** Logo quadrada (ícone); sem ela usa a imagem do card. */
  icon?: string;
}

export const games: StoreGame[] = [
  {
    id: "game-dash-and-crash",
    slug: "dash-and-crash",
    title: "Dash & Crash",
    description: "Corrida e ação cooperativa gratuita na plataforma ON FIRE.",
    about:
      "Dash & Crash é gratuito (R$ 0,00) na ON FIRE. Clique em Adquirir Gratuitamente ou finalize pelo carrinho sem exigir saldo para liberar na sua Biblioteca e jogar via WebGL ou Desktop.",
    price: 0,
    image: "/store/dash-and-crash-capsule.jpg",
    icon: "/store/dash-and-crash-icon.jpg",
    category: "Corrida",
    badge: "GRATUITO",
    developer: "Vertex Lab Studio",
    studioSlug: "vertex-lab",
    availablePlatforms: ["webgl", "pc"],
  },
  {
    id: "game-poker-party",
    slug: "poker-party",
    title: "Poker Party",
    description: "Texas Hold'em multiplayer no bar do porão. Jogue com amigos no navegador ou no PC.",
    about:
      "Reúna sua mesa, escolha seu lugar e dispute partidas de Texas Hold'em com amigos. Explore o bar do porão, entre em salas online ou pratique offline contra bots. Poker Party é desenvolvido pela mesma Vertex Lab Studio de Dash & Crash.",
    price: 0,
    image: "/store/poker-party-capsule.jpg",
    icon: "/store/poker-party-logo.jpg",
    category: "Cartas",
    badge: "NOVO",
    developer: "Vertex Lab Studio",
    studioSlug: "vertex-lab",
    availablePlatforms: ["webgl", "pc"],
  },
  {
    id: "game-circuito-celeste",
    slug: "circuito-celeste",
    title: "Circuito Celeste",
    description: "Corridas arcade em pistas que cruzam o espaço.",
    about:
      "Acelere por circuitos suspensos entre planetas, ajuste seu veículo e descubra atalhos em uma experiência de corrida arcade criada para partidas rápidas.",
    price: 79.9,
    image: "/store/game-circuito-celeste.svg",
    category: "Corrida",
    badge: "DESTAQUE",
    developer: "Estúdio Horizonte",
    studioSlug: "estudio-horizonte",
    availablePlatforms: ["webgl", "pc"],
    discountPercent: 20,
  },
  {
    id: "game-ecos-de-arken",
    slug: "ecos-de-arken",
    title: "Ecos de Arken",
    description: "Explore ruínas antigas em uma aventura fantástica.",
    about:
      "Atravesse ruínas, descubra histórias esquecidas e prepare-se para uma aventura fantástica. Esta página usa conteúdo de catálogo para demonstrar a biblioteca de jogos.",
    price: 119.9,
    image: "/store/game-ecos-de-arken.svg",
    category: "Aventura",
    developer: "Estúdio Raiz",
    studioSlug: "estudio-raiz",
    availablePlatforms: ["pc", "mobile"],
  },
  {
    id: "game-protocolo-eclipse",
    slug: "protocolo-eclipse",
    title: "Protocolo Eclipse",
    description: "Estratégia e ação em uma colônia distante.",
    about:
      "Coordene sua equipe em missões táticas por uma colônia distante. Explore uma aventura multiplataforma com WebGL e versão PC.",
    price: 89.9,
    image: "/store/game-protocolo-eclipse.svg",
    category: "Ação",
    badge: "NOVO",
    developer: "Estúdio Órbita",
    studioSlug: "estudio-orbita",
    availablePlatforms: ["webgl", "pc", "mobile"],
  },
  {
    id: "game-fronteira-neon",
    slug: "fronteira-neon",
    title: "Fronteira Neon",
    description: "Uma jornada por cidades iluminadas e desconhecidas.",
    about:
      "Explore uma cidade futurista, encontre caminhos entre seus distritos e descubra os segredos escondidos sob as luzes de neon.",
    price: 99.9,
    image: "/store/game-fronteira-neon.svg",
    category: "Aventura",
    developer: "Vertex Lab Studio",
    studioSlug: "vertex-lab",
    availablePlatforms: ["webgl"],
    discountPercent: 25,
  },
];

export const gameItems: StoreProduct[] = [
  {
    id: "item-modulo-pulse",
    title: "Módulo Pulse",
    description: "Visual reativo para seu equipamento.",
    price: 12.9,
    image: "/store/item-modulo-pulse.svg",
    category: "Cosmético",
    gameTitle: "Protocolo Eclipse",
    badge: "VISUAL",
  },
  {
    id: "item-lamina-alvorecer",
    title: "Lâmina do Alvorecer",
    description: "Um acabamento especial para sua coleção.",
    price: 8.9,
    image: "/store/item-lamina-alvorecer.svg",
    category: "Equipamento",
    gameTitle: "Ecos de Arken",
  },
  {
    id: "item-rastro-estelar",
    title: "Rastro Estelar",
    description: "Deixe um rastro de luz a cada volta.",
    price: 5.9,
    image: "/store/item-rastro-estelar.svg",
    category: "Efeito",
    gameTitle: "Circuito Celeste",
  },
];

export const gameCategories = ["Todos", "Ação", "Aventura", "Corrida", "Cartas"];

const currency = new Intl.NumberFormat("pt-BR", {
  style: "currency",
  currency: "BRL",
});

export function formatPrice(price: number): string {
  return currency.format(price);
}

/**
 * Price charged after the discount, in cents. Integer half-up rounding, identical to the API's
 * StorePricing.GetEffectivePriceCents, so the price shown is exactly the amount debited.
 */
export function getEffectivePriceCents(priceCents: number, discountPercent = 0): number {
  if (priceCents <= 0) {
    return 0;
  }
  const percent = Math.min(100, Math.max(0, Math.trunc(discountPercent)));
  return percent === 0 ? priceCents : Math.floor((priceCents * (100 - percent) + 50) / 100);
}

export function formatPriceCents(priceCents: number, discountPercent = 0): string {
  if (priceCents <= 0) {
    return "Gratuito";
  }
  return currency.format(getEffectivePriceCents(priceCents, discountPercent) / 100);
}

export function toStoreGameCard(game: StoreGame): StoreGameCard {
  return {
    slug: game.slug,
    title: game.title,
    tagline: game.description,
    category: game.category,
    priceCents: Math.round(game.price * 100),
    discountPercent: game.discountPercent ?? 0,
    iconUrl: game.icon ?? game.image,
    bannerUrl: game.image,
    supportsWebGl: game.availablePlatforms.includes("webgl"),
    supportsWindows: game.availablePlatforms.includes("pc"),
    supportsMobile: game.availablePlatforms.includes("mobile"),
    isFeatured:
      game.badge === "DESTAQUE" ||
      game.slug === "dash-and-crash" ||
      game.slug === "poker-party",
    studio: {
      studioId: game.studioSlug,
      name: game.developer,
      slug: game.studioSlug,
      logoUrl: null,
      isVerified: game.studioSlug === "vertex-lab",
    },
    isOwned: false,
    isWishlisted: false,
  };
}

export function toFallbackGameDetail(slug: string): StoreGameDetail | null {
  const game = games.find((entry) => entry.slug === slug);
  if (!game) {
    return null;
  }
  const card = toStoreGameCard(game);
  return {
    slug: game.slug,
    title: game.title,
    tagline: game.description,
    description: game.about,
    category: game.category,
    priceCents: card.priceCents,
    discountPercent: card.discountPercent,
    iconUrl: game.icon ?? game.image,
    bannerUrl: game.image,
    trailerUrl: null,
    screenshotsJson: JSON.stringify([game.image]),
    minRequirementsJson: JSON.stringify({
      os: "Windows 10 64-bit / Navegador WebGL2",
      cpu: "Dual Core 2.4 GHz",
      ram: "4 GB RAM",
      gpu: "Compatível com WebGL2 / DirectX 11",
      storage: "2 GB disponíveis",
    }),
    recRequirementsJson: JSON.stringify({
      os: "Windows 11 64-bit / Chrome ou Edge atualizados",
      cpu: "Quad Core 3.2 GHz",
      ram: "8 GB RAM",
      gpu: "GTX 1060 / Radeon RX 580",
      storage: "4 GB SSD",
    }),
    latestVersion: "v0.14",
    changelogJson: JSON.stringify([
      {
        version: "v0.14",
        date: "2026-11",
        highlights: [
          "Suporte completo a partida direto no navegador",
          "Melhorias de desempenho e estabilidade nas pistas",
        ],
      },
    ]),
    releaseDateUtc: null,
    supportsWebGl: card.supportsWebGl,
    supportsWindows: card.supportsWindows,
    supportsMobile: card.supportsMobile,
    isOwned: card.isOwned,
    isWishlisted: false,
    isFavorite: false,
    webGlBuildAvailable: card.supportsWebGl,
    windowsBuildAvailable: card.supportsWindows,
    studio: card.studio,
  };
}

export function getFallbackStudio(slug: string): StudioDetail | null {
  const studioGames = games
    .filter((entry) => entry.studioSlug === slug)
    .map(toStoreGameCard);
  if (studioGames.length === 0) {
    return null;
  }
  const studioInfo = studioGames[0].studio!;
  return {
    studioId: studioInfo.studioId,
    name: studioInfo.name,
    slug: studioInfo.slug,
    description:
      "Estúdio parceiro da plataforma ON FIRE com foco em jogos arcade instantâneos via WebGL e builds dedicados para PC.",
    logoUrl: null,
    bannerUrl: studioGames[0].bannerUrl,
    websiteUrl: null,
    isVerified: studioInfo.isVerified,
    followerCount: 14280,
    isFollowing: false,
    games: studioGames,
  };
}

export const marketPreviewItems: MarketItemPreview[] = [
  {
    id: "mkt-turbo-nitro",
    name: "Turbo Nitro Dourado",
    gameTitle: "Dash & Crash",
    rarity: "Épico",
    priceCents: 2400,
    change7dPercent: 18,
    ownedCount: 2,
  },
  {
    id: "mkt-pintura-cobalt",
    name: "Pintura Cobalt Neon",
    gameTitle: "Circuito Celeste",
    rarity: "Raro",
    priceCents: 1850,
    change7dPercent: 9,
    ownedCount: 1,
  },
  {
    id: "mkt-modulo-pulse",
    name: "Módulo Pulse",
    gameTitle: "Protocolo Eclipse",
    rarity: "Comum",
    priceCents: 1290,
    change7dPercent: -3,
    ownedCount: 0,
  },
  {
    id: "mkt-rastro-estelar",
    name: "Rastro Estelar",
    gameTitle: "Fronteira Neon",
    rarity: "Raro",
    priceCents: 1590,
    change7dPercent: 14,
    ownedCount: 1,
  },
];
