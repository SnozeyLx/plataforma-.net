"use client";

import Image from "next/image";
import Link from "next/link";
import { useParams } from "next/navigation";
import { useEffect, useState } from "react";
import { usePlatform } from "@/components/platform-provider";
import {
  apiFetch,
  formatPlaytime,
  getBannerThemeClass,
  resolveAvatarPath,
} from "@/lib/platform-api";
import type { PublicPlayerProfile } from "@/lib/platform-types";

export default function PublicProfilePage() {
  const params = useParams<{ playerName: string }>();
  const playerName = decodeURIComponent(params.playerName);
  return <PublicProfileClient key={playerName} playerName={playerName} />;
}

function PublicProfileClient({ playerName }: { playerName: string }) {
  const { user, openChatWithFriend, openModal, pushToast, refreshSocialData } = usePlatform();

  const [profile, setProfile] = useState<PublicPlayerProfile | null>(null);
  const [loading, setLoading] = useState(true);
  const [notFound, setNotFound] = useState(false);

  useEffect(() => {
    let active = true;
    void apiFetch<PublicPlayerProfile>(`/api/platform/players/${encodeURIComponent(playerName)}`)
      .then((res) => {
        if (active) setProfile(res);
      })
      .catch(() => {
        if (active) setNotFound(true);
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, [playerName, user?.userId]);

  async function handleAddFriend() {
    if (!profile) return;
    try {
      await apiFetch("/api/platform/friends/requests", {
        method: "POST",
        body: JSON.stringify({ targetUserId: profile.userId }),
      });
      await refreshSocialData();
      setProfile((cur) =>
        cur ? { ...cur, hasPendingRequest: true, canSendFriendRequest: false } : cur,
      );
      pushToast({ title: `Solicitação enviada para ${profile.playerName}`, tone: "success" });
    } catch (err) {
      pushToast({
        title: "Não foi possível enviar pedido",
        body: err instanceof Error ? err.message : undefined,
        tone: "error",
      });
    }
  }

  if (loading) {
    return <div className="py-12 text-sm text-slate-400">Carregando perfil público…</div>;
  }

  if (notFound || !profile) {
    return (
      <div className="mx-auto max-w-xl rounded-2xl border border-dashed border-slate-700 bg-[#111827] p-10 text-center">
        <h1 className="font-display text-2xl font-extrabold text-white">Jogador não encontrado</h1>
        <p className="mt-2 text-xs text-slate-400">
          Verifique a gamertag ou se a conta está ativa.
        </p>
      </div>
    );
  }

  const isSelf = user?.userId === profile.userId;

  return (
    <div className="mx-auto max-w-4xl space-y-6">
      <section
        className={`rounded-3xl border border-slate-800 bg-gradient-to-r ${getBannerThemeClass(profile.bannerThemeId)} p-6 md:p-8`}
      >
        <div className="flex flex-wrap items-center justify-between gap-6">
          <div className="flex items-center gap-4">
            <Image
              src={resolveAvatarPath(profile.profileIconId)}
              alt={profile.playerName}
              width={72}
              height={72}
              className="rounded-2xl border-2 border-emerald-400"
            />
            <div>
              <div className="flex flex-wrap items-center gap-2">
                <h1 className="font-display text-3xl font-extrabold text-white">
                  {profile.playerName}
                </h1>
                <span className="rounded-full bg-[#0A0E17]/80 px-2.5 py-0.5 font-mono-num text-xs font-bold text-amber-300">
                  NÍVEL {profile.platformLevel}
                </span>
              </div>
              <p className="mt-1 text-xs font-semibold">
                {profile.isOnline ? (
                  <span className="text-emerald-400">● Online agora</span>
                ) : (
                  <span className="text-slate-400">○ Offline</span>
                )}
              </p>
              {!profile.isPrivateProfile && profile.bio && (
                <p className="mt-2 max-w-lg text-xs text-slate-200">{profile.bio}</p>
              )}
            </div>
          </div>

          {!isSelf && user && (
            <div className="flex flex-wrap gap-2 text-xs font-bold">
              {profile.isFriend && (
                <button
                  type="button"
                  onClick={() => openChatWithFriend(profile.userId)}
                  className="rounded-xl bg-orange-500 px-4 py-2 text-slate-950"
                >
                  Enviar Mensagem
                </button>
              )}
              {profile.canSendFriendRequest && (
                <button
                  type="button"
                  onClick={() => void handleAddFriend()}
                  className="rounded-xl bg-sky-400 px-4 py-2 text-slate-950"
                >
                  + Adicionar Amigo
                </button>
              )}
              {profile.hasPendingRequest && (
                <span className="rounded-xl border border-slate-700 bg-[#0A0E17]/80 px-4 py-2 text-amber-300">
                  Solicitação Pendente
                </span>
              )}
              {profile.isFriend && (
                <button
                  type="button"
                  onClick={() =>
                    openModal({
                      kind: "confirm-remove-friend",
                      friend: { userId: profile.userId, playerName: profile.playerName },
                    })
                  }
                  className="rounded-xl border border-slate-700 bg-[#0A0E17]/80 px-3 py-2 text-slate-300"
                >
                  Remover Amigo
                </button>
              )}
              {!profile.isBlocked && (
                <button
                  type="button"
                  onClick={() =>
                    openModal({
                      kind: "confirm-block",
                      player: { userId: profile.userId, playerName: profile.playerName },
                    })
                  }
                  className="rounded-xl border border-rose-800 bg-rose-950/60 px-3 py-2 text-rose-300"
                >
                  Bloquear
                </button>
              )}
            </div>
          )}
        </div>
      </section>

      <div className="rounded-xl border border-sky-500/30 bg-sky-950/25 px-4 py-2.5 text-xs text-sky-200">
        Convites para jogar partidas acontecem <b>diretamente dentro do jogo</b>.
      </div>

      {profile.isPrivateProfile ? (
        <div className="rounded-2xl border border-slate-800 bg-[#111827] p-8 text-center text-sm text-slate-400">
          Este perfil está configurado como privado pelo jogador.
        </div>
      ) : (
        <section className="rounded-2xl border border-slate-800 bg-[#111827] p-6">
          <h2 className="font-display mb-4 text-xl font-extrabold text-white">
            Jogos Recentes
          </h2>
          {profile.games.length === 0 ? (
            <p className="text-xs text-slate-400">
              Nenhum jogo exibido ou biblioteca oculta nas configurações de privacidade.
            </p>
          ) : (
            <div className="grid gap-3 md:grid-cols-2">
              {profile.games.map((g) => (
                <Link
                  key={g.slug}
                  href={`/jogos/${encodeURIComponent(g.slug)}`}
                  className="flex items-center justify-between rounded-xl border border-slate-800 bg-[#162033] p-4 hover:border-sky-400"
                >
                  <div>
                    <b className="text-sm text-white">{g.title}</b>
                    <span className="block text-xs text-slate-400">
                      Nível {g.level} no jogo
                    </span>
                  </div>
                  <span className="font-mono-num text-xs font-bold text-sky-400">
                    {formatPlaytime(g.totalPlaytimeSeconds)}
                  </span>
                </Link>
              ))}
            </div>
          )}
        </section>
      )}
    </div>
  );
}
