import type { Metadata } from "next";
import { PlatformProvider } from "@/components/platform-provider";
import { PlatformShell } from "@/components/platform-shell";
import "./globals.css";

export const metadata: Metadata = {
  title: "ON FIRE | Plataforma de Jogos WebGL, PC e Mobile",
  description:
    "Jogue direto no navegador via WebGL, gerencie sua biblioteca no Launcher Windows, converse com amigos e acompanhe suas conquistas na ON FIRE.",
  icons: {
    icon: "/on-fire-logo-v1.svg",
  },
};

export default function RootLayout({ children }: LayoutProps<"/">) {
  return (
    <html lang="pt-BR">
      <head>
        <link rel="preconnect" href="https://fonts.googleapis.com" />
        <link rel="preconnect" href="https://fonts.gstatic.com" crossOrigin="anonymous" />
        <link
          href="https://fonts.googleapis.com/css2?family=Inter:wght@400;500;600;700&family=JetBrains+Mono:wght@500;700&family=Oxanium:wght@700;800&family=Space+Grotesk:wght@500;600;700&display=swap"
          rel="stylesheet"
        />
      </head>
      <body>
        <PlatformProvider>
          <PlatformShell>{children}</PlatformShell>
        </PlatformProvider>
      </body>
    </html>
  );
}
