"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useState, type FormEvent } from "react";
import { usePlatform } from "@/components/platform-provider";
import { apiFetch } from "@/lib/platform-api";

function getSafeNextPath(): string {
  if (typeof window === "undefined") {
    return "/";
  }

  const next = new URLSearchParams(window.location.search).get("next");
  if (!next || !next.startsWith("/") || next.startsWith("//") || next.startsWith("/entrar")) {
    return "/";
  }

  return next;
}

export default function LoginPage() {
  const router = useRouter();
  const { user, refreshSession, pushToast } = usePlatform();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [submitting, setSubmitting] = useState(false);
  const [errorMsg, setErrorMsg] = useState("");
  // Second step (2FA): shown when the password is right and the account has 2FA on.
  const [needsCode, setNeedsCode] = useState(false);
  const [useRecoveryCode, setUseRecoveryCode] = useState(false);
  const [code, setCode] = useState("");

  useEffect(() => {
    if (user) {
      router.replace(getSafeNextPath());
    }
  }, [router, user]);

  async function handleSubmit(e: FormEvent) {
    e.preventDefault();
    setSubmitting(true);
    setErrorMsg("");

    try {
      const result = await apiFetch<{ authenticated?: boolean; twoFactorRequired?: boolean }>("/api/auth/login", {
        method: "POST",
        body: JSON.stringify({
          email: email.trim(),
          password,
          clientPlatform: "Web",
        }),
      });
      if (result?.twoFactorRequired) {
        setPassword("");
        setCode("");
        setUseRecoveryCode(false);
        setNeedsCode(true);
        return;
      }
      await finishLogin();
    } catch (err) {
      setErrorMsg(
        err instanceof Error ? err.message : "E-mail ou senha inválidos.",
      );
    } finally {
      setSubmitting(false);
    }
  }

  async function finishLogin() {
    await refreshSession();
    pushToast({ title: "Bem-vindo de volta à ON FIRE!", tone: "success" });
    router.replace(getSafeNextPath());
  }

  async function handleCodeSubmit(e: FormEvent) {
    e.preventDefault();
    setSubmitting(true);
    setErrorMsg("");

    try {
      await apiFetch("/api/auth/login/2fa", {
        method: "POST",
        body: JSON.stringify(useRecoveryCode ? { recoveryCode: code.trim() } : { code: code.replace(/\s/g, "") }),
      });
      await finishLogin();
    } catch (err) {
      const message = err instanceof Error ? err.message : "Código inválido.";
      if (message.startsWith("A verificação expirou")) {
        setNeedsCode(false);
      }
      setErrorMsg(message);
      setCode("");
    } finally {
      setSubmitting(false);
    }
  }

  function backToPassword() {
    setNeedsCode(false);
    setCode("");
    setErrorMsg("");
  }

  return (
    <div className="mx-auto grid max-w-4xl items-center gap-8 py-6 lg:grid-cols-2">
      <div className="space-y-4">
        <span className="rounded-full border border-orange-500/40 bg-orange-500/15 px-3 py-1 text-[11px] font-extrabold text-orange-300">
          ACESSO ÚNICO · WEB + LAUNCHER + MOBILE
        </span>
        <h1 className="font-display text-4xl font-extrabold text-white">
          Entre na ON FIRE
        </h1>
        <p className="text-sm leading-relaxed text-slate-300">
          Acesse sua biblioteca unificada, jogue títulos WebGL direto no navegador, acompanhe
          conquistas e converse com seus amigos em tempo real.
        </p>
        <div className="rounded-2xl border border-slate-800 bg-[#111827] p-4 text-xs text-slate-400">
          <b className="text-sky-400">Proteja sua conta:</b> ative a autenticação em 2 etapas (2FA) em
          Perfil → Segurança. Depois disso, além da senha, o login pede o código do seu aplicativo
          autenticador.
        </div>
      </div>

      {needsCode ? (
        <form
          onSubmit={handleCodeSubmit}
          className="space-y-4 rounded-3xl border border-slate-800 bg-[#111827] p-7 shadow-2xl"
        >
          <h2 className="font-display text-2xl font-extrabold text-white">Verificação em 2 etapas</h2>
          <p className="text-xs leading-relaxed text-slate-400">
            {useRecoveryCode
              ? "Digite um dos seus códigos de recuperação. Cada código funciona uma única vez."
              : "Abra o aplicativo autenticador no celular e digite o código de 6 dígitos da ON FIRE."}
          </p>
          <div>
            <label className="mb-1.5 block text-xs font-semibold text-slate-300">
              {useRecoveryCode ? "Código de recuperação" : "Código do aplicativo"}
            </label>
            <input
              key={useRecoveryCode ? "recovery" : "totp"}
              required
              autoFocus
              autoComplete="one-time-code"
              inputMode={useRecoveryCode ? "text" : "numeric"}
              maxLength={useRecoveryCode ? 32 : 7}
              value={code}
              onChange={(e) => setCode(e.target.value)}
              placeholder={useRecoveryCode ? "XXXXX-XXXXX" : "000000"}
              className="w-full rounded-xl border border-slate-700 bg-[#162033] px-4 py-3 text-center font-mono text-lg tracking-[0.3em] text-white outline-none focus:border-sky-400"
            />
          </div>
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
            {submitting ? "Verificando…" : "Confirmar e Entrar"}
          </button>
          <div className="flex items-center justify-between text-xs">
            <button
              type="button"
              onClick={() => {
                setUseRecoveryCode((current) => !current);
                setCode("");
                setErrorMsg("");
              }}
              className="font-semibold text-sky-400 hover:underline"
            >
              {useRecoveryCode ? "Usar o código do aplicativo" : "Sem acesso ao celular? Usar código de recuperação"}
            </button>
            <button type="button" onClick={backToPassword} className="text-slate-400 hover:text-white">
              ← Voltar
            </button>
          </div>
        </form>
      ) : (
      <form
        onSubmit={handleSubmit}
        className="space-y-4 rounded-3xl border border-slate-800 bg-[#111827] p-7 shadow-2xl"
      >
        <h2 className="font-display text-2xl font-extrabold text-white">Fazer Login</h2>
        <div>
          <label className="mb-1.5 block text-xs font-semibold text-slate-300">E-mail</label>
          <input
            type="email"
            required
            value={email}
            onChange={(e) => setEmail(e.target.value)}
            placeholder="voce@exemplo.com"
            className="w-full rounded-xl border border-slate-700 bg-[#162033] px-4 py-3 text-sm text-white outline-none focus:border-sky-400"
          />
        </div>
        <div>
          <div className="mb-1.5 flex items-center justify-between text-xs">
            <label className="font-semibold text-slate-300">Senha</label>
            <Link href="/recuperar-senha" className="font-semibold text-sky-400 hover:underline">
              Esqueci minha senha
            </Link>
          </div>
          <input
            type="password"
            required
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            placeholder="••••••••••••"
            className="w-full rounded-xl border border-slate-700 bg-[#162033] px-4 py-3 text-sm text-white outline-none focus:border-sky-400"
          />
        </div>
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
          {submitting ? "Entrando…" : "Entrar na Conta"}
        </button>
        <p className="text-center text-xs text-slate-400">
          Ainda não tem conta?{" "}
          <Link href="/criar-conta" className="font-bold text-sky-400 hover:underline">
            Criar conta gratuita
          </Link>
        </p>
      </form>
      )}
    </div>
  );
}
