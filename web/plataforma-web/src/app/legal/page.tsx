import Link from "next/link";

export default function LegalPage() {
  return (
    <div className="mx-auto max-w-3xl space-y-6 rounded-3xl border border-slate-800 bg-[#111827] p-8">
      <h1 className="font-display text-3xl font-extrabold text-white">
        Termos de Uso &amp; Privacidade (LGPD)
      </h1>
      <section className="space-y-2 text-sm text-slate-300">
        <h2 className="font-display text-lg font-bold text-sky-400">1. Conta e Identidade</h2>
        <p>
          Seu e-mail é usado exclusivamente para autenticação e recuperação de conta. Outros
          jogadores descobrem você apenas pela sua Gamertag configurada no perfil.
        </p>
      </section>
      <section className="space-y-2 text-sm text-slate-300">
        <h2 className="font-display text-lg font-bold text-sky-400">2. Privacidade e Desativação</h2>
        <p>
          Você pode ajustar a visibilidade do perfil e da biblioteca na aba Dados do Usuário ou
          solicitar a desativação da conta a qualquer momento em{" "}
          <Link href="/perfil" className="text-orange-400 underline">
            Perfil → Dados do Usuário
          </Link>
          .
        </p>
      </section>
    </div>
  );
}
