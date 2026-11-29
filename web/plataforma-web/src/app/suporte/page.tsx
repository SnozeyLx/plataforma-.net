import Link from "next/link";

export default function SupportPage() {
  return (
    <div className="mx-auto max-w-3xl space-y-6 rounded-3xl border border-slate-800 bg-[#111827] p-8">
      <h1 className="font-display text-3xl font-extrabold text-white">
        Central de Suporte ON FIRE
      </h1>
      <div className="grid gap-4 md:grid-cols-2 text-xs">
        <div className="rounded-2xl border border-slate-800 bg-[#162033] p-5 space-y-2">
          <b className="text-sm text-sky-300">Problemas ao abrir WebGL</b>
          <p className="text-slate-300">
            Ative a aceleração de hardware no Chrome ou Edge, ou baixe a versão nativa pelo{" "}
            <Link href="/launcher" className="text-orange-400 underline">
              Launcher Windows
            </Link>
            .
          </p>
        </div>
        <div className="rounded-2xl border border-slate-800 bg-[#162033] p-5 space-y-2">
          <b className="text-sm text-sky-300">Segurança &amp; Bloqueio de Jogadores</b>
          <p className="text-slate-300">
            Use o botão Bloquear no Chat 1:1 ou no Perfil Público do usuário para encerrar contatos
            indesejados imediatamente.
          </p>
        </div>
      </div>
    </div>
  );
}
