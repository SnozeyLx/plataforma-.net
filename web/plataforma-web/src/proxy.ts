import { NextResponse, type NextRequest } from "next/server";

const accessTokenCookie = "platform_access";
const refreshTokenCookie = "platform_refresh";

const PUBLIC_PATHS = [
  "/entrar",
  "/criar-conta",
  "/recuperar-senha",
  "/redefinir-senha",
  "/legal",
];

function isPublicPath(pathname: string): boolean {
  if (
    pathname.startsWith("/api/") ||
    pathname.startsWith("/_next/") ||
    pathname.startsWith("/store/") ||
    pathname.startsWith("/avatars/")
  ) {
    return true;
  }

  if (/\.(?:svg|png|jpg|jpeg|gif|webp|ico|css|js|map|woff2?)$/i.test(pathname)) {
    return true;
  }

  return PUBLIC_PATHS.some(
    (prefix) => pathname === prefix || pathname.startsWith(`${prefix}/`),
  );
}

export function proxy(request: NextRequest): NextResponse {
  const { pathname, search } = request.nextUrl;

  if (isPublicPath(pathname)) {
    return NextResponse.next();
  }

  const hasAccess = Boolean(request.cookies.get(accessTokenCookie)?.value);
  const hasRefresh = Boolean(request.cookies.get(refreshTokenCookie)?.value);

  if (!hasAccess && !hasRefresh) {
    const loginUrl = request.nextUrl.clone();
    loginUrl.pathname = "/entrar";
    const intended = `${pathname}${search}`;
    if (intended && intended !== "/") {
      loginUrl.searchParams.set("next", intended);
    } else {
      loginUrl.search = "";
    }
    return NextResponse.redirect(loginUrl);
  }

  return NextResponse.next();
}

export const config = {
  matcher: ["/((?!_next/static|_next/image).*)"],
};
