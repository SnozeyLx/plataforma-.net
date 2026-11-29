"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState, type FormEvent } from "react";
import { usePlatform } from "@/components/platform-provider";
import {
  PASSWORD_REQUIREMENTS_HINT,
  validatePasswordComplexity,
} from "@/lib/password-policy";
import { apiFetch } from "@/lib/platform-api";

export default function RegisterPage() {
  const router = useRouter();
  const { pushToast } = usePlatform();

  const [email, setEmail] = useState("");
  const [playerName, setPlayerName] = useState("");
  const [password, setPassword] = useState("");
  const [acceptTerms, setAcceptTerms] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [errorMsg, setErrorMsg] = useState("");

  async function handleSubmit(e: FormEvent) {
    e.preventDefault();
    setErrorMsg("");

    if (!/^[a-zA-Z0-9_]{3,24}$/.test(playerName.trim())) {
      setErrorMsg("Gamertag precisa ter 3–24 caracteres (letras, números ou _).");
      return;
    }

    const complexity = validatePasswordComplexity(password);
    if (!complexity.isValid) {
      setErrorMsg(complexity.error ?? PASSWORD_REQUIREMENTS_HINT);
      return;
    }

    if (!acceptTerms) {
      setErrorMsg("Aceite os Termos de Uso e a Política de Privacidade para continuar.");
      return;
    }

    setSubmitting(true);
    try {
      await apiFetch("/api/auth/register", {
        method: "POST",
        body: JSON.stringify({
          email: email.trim(),
          playerName: playerName.trim(),
          password,
          acceptTerms: true,
        }),
      });
      pushToast({
        title: "Conta criada com sucesso!",
        body: "Agora faça login com seu e-mail e senha.",
        tone: "success",
      });
      router.push("/entrar");
    } catch (err) {
      setErrorMsg(err instanceof Error ? err.message : "Erro ao criar conta.");
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <div className="mx-auto grid max-w-4xl items-center gap-8 py-6 lg:grid-cols-2">
      <div className="space-y-4">
        <span className="rounded-full border border-sky-500/40 bg-sky-500/15 px-3 py-1 text-[11px] font-extrabold text-sky-300">
          CONTA GRATUITA · ON FIRE
        </span>
        <h1 className="font-display text-4xl font-extrabold text-white">
          Crie sua identidade de jogador
        </h1>
        <p className="text-sm leading-relaxed text-slate-300">
          Sua gamertag identifica você nos rankings, conquistas, lista de amigos e chat 1:1 sem
          expor seu e-mail pessoal para outros jogadores.
        </p>
      </div>

      <form
        onSubmit={handleSubmit}
        className="space-y-4 rounded-3xl border border-slate-800 bg-[#111827] p-7 shadow-2xl"
      >
        <h2 className="font-display text-2xl font-extrabold text-white">Criar Conta</h2>
        <div>
          <label className="mb-1 block text-xs font-semibold text-slate-300">E-mail</label>
          <input
            type="email"
            required
            value={email}
            onChange={(e) => setEmail(e.target.value)}
            placeholder="voce@exemplo.com"
            className="w-full rounded-xl border border-slate-700 bg-[#162033] px-4 py-2.5 text-sm text-white outline-none focus:border-sky-400"
          />
        </div>
        <div>
          <label className="mb-1 block text-xs font-semibold text-slate-300">
            Gamertag (3–24 caracteres, letras/números/_)
          </label>
          <input
            type="text"
            required
            value={playerName}
            onChange={(e) => setPlayerName(e.target.value)}
            placeholder="Ex.: PlayerOne"
            className="w-full rounded-xl border border-slate-700 bg-[#162033] px-4 py-2.5 text-sm text-white outline-none focus:border-sky-400"
          />
        </div>
        <div>
          <label className="mb-1 block text-xs font-semibold text-slate-300">Senha</label>
          <input
            type="password"
            required
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            placeholder="Mínimo 12 caracteres"
            className="w-full rounded-xl border border-slate-700 bg-[#162033] px-4 py-2.5 text-sm text-white outline-none focus:border-sky-400"
          />
          <span className="mt-1 block text-[11px] text-slate-400">
            {PASSWORD_REQUIREMENTS_HINT}
          </span>
        </div>
        <label className="flex items-start gap-2 text-xs text-slate-300">
          <input
            type="checkbox"
            checked={acceptTerms}
            onChange={(e) => setAcceptTerms(e.target.checked)}
            className="mt-0.5"
          />
          <span>
            Li e aceito os{" "}
            <Link href="/legal" className="font-bold text-sky-400 underline">
              Termos de Uso e Política de Privacidade (LGPD)
            </Link>
            .
          </span>
        </label>
        {errorMsg && (
          <p className="rounded-xl border border-rose-800 bg-rose-950/50 px-3.5 py-2 text-xs text-rose-300">
            {errorMsg}
          </p>
        )}
        <button
          type="submit"
          disabled={submitting}
          className="w-full rounded-xl bg-orange-500 py-3 text-sm font-extrabold text-slate-950 hover:bg-orange-400"
        >
          {submitting ? "Criando conta…" : "Criar Conta"}
        </button>
        <p className="text-center text-xs text-slate-400">
          Já possui conta?{" "}
          <Link href="/entrar" className="font-bold text-sky-400 hover:underline">
            Entrar
          </Link>
        </p>
      </form>
    </div>
  );
}
