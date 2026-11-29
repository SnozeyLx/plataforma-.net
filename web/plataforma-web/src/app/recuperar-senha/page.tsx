"use client";

import Link from "next/link";
import { useState, type FormEvent } from "react";
import { apiFetch } from "@/lib/platform-api";

export default function ForgotPasswordPage() {
  const [email, setEmail] = useState("");
  const [submitting, setSubmitting] = useState(false);
  const [sentMessage, setSentMessage] = useState("");
  const [errorMsg, setErrorMsg] = useState("");

  async function handleSubmit(e: FormEvent) {
    e.preventDefault();
    setSubmitting(true);
    setErrorMsg("");
    setSentMessage("");
    try {
      const res = await apiFetch<{ message: string }>("/api/auth/forgot-password", {
        method: "POST",
        body: JSON.stringify({ email: email.trim() }),
      });
      setSentMessage(
        res?.message ??
          "Se existir uma conta com esse e-mail, enviaremos o link de redefinição.",
      );
    } catch (err) {
      setErrorMsg(err instanceof Error ? err.message : "Erro ao solicitar recuperação.");
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <div className="mx-auto grid max-w-4xl items-start gap-8 py-6 lg:grid-cols-2">
      <form
        onSubmit={handleSubmit}
        className="space-y-4 rounded-3xl border border-slate-800 bg-[#111827] p-7"
      >
        <Link href="/entrar" className="text-xs font-bold text-sky-400 hover:underline">
          ← Voltar para Login
        </Link>
        <div>
          <span className="text-[11px] font-bold tracking-wider text-sky-400">
            ETAPA 1 · RECUPERAÇÃO DE ACESSO
          </span>
          <h1 className="font-display text-2xl font-extrabold text-white">Esqueci minha senha</h1>
        </div>
        <p className="text-xs leading-relaxed text-slate-400">
          Informe o e-mail cadastrado. Enviaremos um link seguro para redefinir sua senha.
        </p>
        <input
          type="email"
          required
          value={email}
          onChange={(e) => setEmail(e.target.value)}
          placeholder="seu@email.com"
          className="w-full rounded-xl border border-slate-700 bg-[#162033] px-4 py-3 text-sm text-white outline-none focus:border-sky-400"
        />
        {sentMessage && (
          <div className="rounded-xl border border-emerald-700 bg-emerald-950/50 p-3 text-xs text-emerald-300">
            {sentMessage}
          </div>
        )}
        {errorMsg && (
          <div className="rounded-xl border border-rose-800 bg-rose-950/50 p-3 text-xs text-rose-300">
            {errorMsg}
          </div>
        )}
        <button
          type="submit"
          disabled={submitting}
          className="w-full rounded-xl bg-orange-500 py-3 text-sm font-extrabold text-slate-950"
        >
          {submitting ? "Enviando…" : "Enviar Link de Recuperação"}
        </button>
      </form>

      <div className="space-y-3 rounded-3xl border border-amber-700/50 bg-[#111827] p-7">
        <span className="rounded-full border border-amber-600 bg-amber-950/60 px-2.5 py-0.5 text-[10px] font-extrabold text-amber-300">
          FASE 2 · FUTURO (UI PRONTA)
        </span>
        <h2 className="font-display text-xl font-extrabold text-white">
          Verificação por App Autenticador (2FA)
        </h2>
        <p className="text-xs leading-relaxed text-slate-400">
          Na Fase 2, contas com 2FA ativo também poderão confirmar a recuperação usando o código de
          6 dígitos do aplicativo autenticador ou códigos de reserva.
        </p>
      </div>
    </div>
  );
}
