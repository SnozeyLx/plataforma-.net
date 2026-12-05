"use client";

import { useEffect, useState, type FormEvent } from "react";
import { apiFetch } from "@/lib/platform-api";

interface TwoFactorStatus {
  enabled: boolean;
  recoveryCodesLeft: number;
}

interface TwoFactorSetup {
  sharedKey: string;
  authenticatorUri: string;
  qrCodeDataUri: string;
}

interface RecoveryCodes {
  recoveryCodes: string[];
}

type Stage = "loading" | "overview" | "scan" | "codes" | "regenerate" | "disable";

interface TwoFactorPanelProps {
  onClose: () => void;
  onToast: (toast: { title: string; body?: string; tone?: "success" | "error" | "info" }) => void;
}

const inputClass =
  "w-full rounded-xl border border-slate-700 bg-[#162033] px-4 py-2.5 text-sm text-white outline-none focus:border-sky-400";

/** Turns two-factor authentication (authenticator app + recovery codes) on and off for the signed-in account. */
export function TwoFactorPanel({ onClose, onToast }: TwoFactorPanelProps) {
  const [stage, setStage] = useState<Stage>("loading");
  const [status, setStatus] = useState<TwoFactorStatus | null>(null);
  const [setup, setSetup] = useState<TwoFactorSetup | null>(null);
  const [codes, setCodes] = useState<string[]>([]);
  const [code, setCode] = useState("");
  const [password, setPassword] = useState("");
  const [useRecoveryCode, setUseRecoveryCode] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [errorMsg, setErrorMsg] = useState("");
  const [copied, setCopied] = useState(false);

  useEffect(() => {
    let active = true;
    void apiFetch<TwoFactorStatus>("/api/platform/auth/2fa")
      .then((loaded) => {
        if (!active) return;
        setStatus(loaded);
        setStage("overview");
      })
      .catch((err) => {
        if (!active) return;
        setErrorMsg(err instanceof Error ? err.message : "Não foi possível carregar a segurança da conta.");
        setStage("overview");
      });
    return () => {
      active = false;
    };
  }, []);

  function go(next: Stage) {
    setCode("");
    setPassword("");
    setUseRecoveryCode(false);
    setErrorMsg("");
    setStage(next);
  }

  async function run(action: () => Promise<void>) {
    setSubmitting(true);
    setErrorMsg("");
    try {
      await action();
    } catch (err) {
      setErrorMsg(err instanceof Error ? err.message : "Não foi possível concluir a operação.");
    } finally {
      setSubmitting(false);
    }
  }

  function startSetup() {
    void run(async () => {
      const created = await apiFetch<TwoFactorSetup>("/api/platform/auth/2fa/setup", { method: "POST" });
      setSetup(created);
      go("scan");
    });
  }

  function handleEnable(event: FormEvent) {
    event.preventDefault();
    void run(async () => {
      const result = await apiFetch<RecoveryCodes>("/api/platform/auth/2fa/enable", {
        method: "POST",
        body: JSON.stringify({ code: code.replace(/\s/g, "") }),
      });
      setCodes(result.recoveryCodes);
      setStatus({ enabled: true, recoveryCodesLeft: result.recoveryCodes.length });
      setSetup(null);
      go("codes");
      onToast({ title: "Autenticação em 2 etapas ativada!", tone: "success" });
    });
  }

  function handleRegenerate(event: FormEvent) {
    event.preventDefault();
    void run(async () => {
      const result = await apiFetch<RecoveryCodes>("/api/platform/auth/2fa/recovery-codes", {
        method: "POST",
        body: JSON.stringify({ code: code.replace(/\s/g, "") }),
      });
      setCodes(result.recoveryCodes);
      setStatus({ enabled: true, recoveryCodesLeft: result.recoveryCodes.length });
      go("codes");
      onToast({ title: "Novos códigos de recuperação gerados", body: "Os códigos antigos deixaram de funcionar.", tone: "success" });
    });
  }

  function handleDisable(event: FormEvent) {
    event.preventDefault();
    void run(async () => {
      await apiFetch("/api/platform/auth/2fa/disable", {
        method: "POST",
        body: JSON.stringify(
          useRecoveryCode
            ? { currentPassword: password, recoveryCode: code.trim() }
            : { currentPassword: password, code: code.replace(/\s/g, "") },
        ),
      });
      setStatus({ enabled: false, recoveryCodesLeft: 0 });
      go("overview");
      onToast({ title: "Autenticação em 2 etapas desativada", tone: "info" });
    });
  }

  async function copyCodes() {
    try {
      await navigator.clipboard.writeText(codes.join("\n"));
      setCopied(true);
      window.setTimeout(() => setCopied(false), 2500);
    } catch {
      // Clipboard blocked: the codes stay on screen to be written down.
    }
  }

  function downloadCodes() {
    const content = `Códigos de recuperação ON FIRE (cada um funciona uma única vez)\n\n${codes.join("\n")}\n`;
    const url = URL.createObjectURL(new Blob([content], { type: "text/plain;charset=utf-8" }));
    const link = document.createElement("a");
    link.href = url;
    link.download = "on-fire-codigos-de-recuperacao.txt";
    link.click();
    URL.revokeObjectURL(url);
  }

  const codeInput = (placeholder = "000000") => (
    <input
      required
      autoFocus
      autoComplete="one-time-code"
      inputMode={useRecoveryCode ? "text" : "numeric"}
      maxLength={useRecoveryCode ? 32 : 7}
      value={code}
      onChange={(e) => setCode(e.target.value)}
      placeholder={useRecoveryCode ? "XXXXX-XXXXX" : placeholder}
      className={`${inputClass} text-center font-mono tracking-[0.3em]`}
    />
  );

  const error = errorMsg && (
    <p className="rounded-xl border border-rose-800 bg-rose-950/50 px-3.5 py-2 text-xs text-rose-300">{errorMsg}</p>
  );

  return (
    <div className="space-y-4">
      <div className="flex items-start justify-between">
        <div>
          <span className="text-[11px] font-bold tracking-wider text-sky-400">SEGURANÇA DA CONTA</span>
          <h3 className="font-display text-xl font-extrabold">Autenticação em 2 Etapas (2FA)</h3>
        </div>
        <button type="button" onClick={onClose} className="text-slate-400 hover:text-white">
          ✕
        </button>
      </div>

      {stage === "loading" && <p className="text-xs text-slate-400">Carregando…</p>}

      {stage === "overview" && (
        <div className="space-y-4">
          {status?.enabled ? (
            <div className="rounded-xl border border-emerald-700/60 bg-emerald-950/30 p-4 text-xs text-emerald-200">
              <b className="text-sm text-emerald-300">● Ativa.</b> O login pede o código do aplicativo autenticador
              além da senha. Códigos de recuperação restantes: <b>{status.recoveryCodesLeft}</b>.
              {status.recoveryCodesLeft <= 3 && " Gere novos códigos para não ficar sem acesso."}
            </div>
          ) : (
            <p className="text-xs leading-relaxed text-slate-300">
              Com a 2FA ativa, quem souber a sua senha ainda precisa do código de 6 dígitos que o seu celular gera
              a cada 30 segundos. Use um aplicativo autenticador, como Google Authenticator, Microsoft
              Authenticator ou Authy.
            </p>
          )}
          {error}
          <div className="flex flex-wrap justify-end gap-2">
            {status?.enabled ? (
              <>
                <button
                  type="button"
                  onClick={() => go("regenerate")}
                  className="rounded-xl border border-slate-700 px-4 py-2 text-xs font-bold text-slate-200 hover:border-sky-400"
                >
                  Gerar novos códigos de recuperação
                </button>
                <button
                  type="button"
                  onClick={() => go("disable")}
                  className="rounded-xl border border-rose-800 px-4 py-2 text-xs font-bold text-rose-300 hover:bg-rose-950/50"
                >
                  Desativar 2FA
                </button>
              </>
            ) : (
              <button
                type="button"
                disabled={submitting || status === null}
                onClick={startSetup}
                className="rounded-xl bg-orange-500 px-5 py-2 text-xs font-extrabold text-slate-950 hover:bg-orange-400 disabled:opacity-60"
              >
                {submitting ? "Gerando QR code…" : "Ativar 2FA"}
              </button>
            )}
          </div>
        </div>
      )}

      {stage === "scan" && setup && (
        <form onSubmit={handleEnable} className="space-y-4">
          <ol className="list-decimal space-y-1 pl-4 text-xs text-slate-300">
            <li>No aplicativo autenticador, adicione uma conta e escaneie o QR code.</li>
            <li>Digite o código de 6 dígitos que aparecer para confirmar.</li>
          </ol>
          <div className="flex flex-col items-center gap-4 rounded-xl border border-slate-800 bg-[#162033] p-4 sm:flex-row">
            {/* eslint-disable-next-line @next/next/no-img-element -- data URI generated by the API */}
            <img src={setup.qrCodeDataUri} alt="QR code para o aplicativo autenticador" className="h-40 w-40 rounded-lg bg-white p-1" />
            <div className="space-y-1 text-xs text-slate-400">
              <p>Não consegue escanear? Digite esta chave no aplicativo:</p>
              <p className="select-all break-all rounded-lg bg-[#0A0E17] px-3 py-2 font-mono text-amber-300">{setup.sharedKey}</p>
            </div>
          </div>
          {codeInput()}
          {error}
          <div className="flex justify-end gap-2">
            <button type="button" onClick={() => go("overview")} className="rounded-xl px-4 py-2 text-xs font-bold text-slate-400 hover:text-white">
              Cancelar
            </button>
            <button
              type="submit"
              disabled={submitting}
              className="rounded-xl bg-orange-500 px-5 py-2 text-xs font-extrabold text-slate-950 hover:bg-orange-400 disabled:opacity-60"
            >
              {submitting ? "Confirmando…" : "Confirmar e Ativar"}
            </button>
          </div>
        </form>
      )}

      {stage === "codes" && (
        <div className="space-y-4">
          <div className="rounded-xl border border-amber-700/60 bg-amber-950/30 p-4 text-xs text-amber-200">
            <b>Guarde estes códigos agora.</b> Eles não serão mostrados de novo. Cada um permite entrar uma única
            vez se você perder o celular.
          </div>
          <div className="grid grid-cols-2 gap-2 rounded-xl bg-[#0A0E17] p-4 font-mono text-sm text-slate-100">
            {codes.map((recovery) => (
              <span key={recovery}>{recovery}</span>
            ))}
          </div>
          <div className="flex flex-wrap justify-end gap-2">
            <button type="button" onClick={copyCodes} className="rounded-xl border border-slate-700 px-4 py-2 text-xs font-bold text-slate-200 hover:border-sky-400">
              {copied ? "Copiado!" : "Copiar"}
            </button>
            <button type="button" onClick={downloadCodes} className="rounded-xl border border-slate-700 px-4 py-2 text-xs font-bold text-slate-200 hover:border-sky-400">
              Baixar .txt
            </button>
            <button
              type="button"
              onClick={() => {
                setCodes([]);
                go("overview");
              }}
              className="rounded-xl bg-orange-500 px-5 py-2 text-xs font-extrabold text-slate-950 hover:bg-orange-400"
            >
              Já guardei
            </button>
          </div>
        </div>
      )}

      {stage === "regenerate" && (
        <form onSubmit={handleRegenerate} className="space-y-4">
          <p className="text-xs text-slate-300">
            Digite o código atual do aplicativo. Os códigos de recuperação antigos deixarão de funcionar.
          </p>
          {codeInput()}
          {error}
          <div className="flex justify-end gap-2">
            <button type="button" onClick={() => go("overview")} className="rounded-xl px-4 py-2 text-xs font-bold text-slate-400 hover:text-white">
              Cancelar
            </button>
            <button
              type="submit"
              disabled={submitting}
              className="rounded-xl bg-orange-500 px-5 py-2 text-xs font-extrabold text-slate-950 hover:bg-orange-400 disabled:opacity-60"
            >
              {submitting ? "Gerando…" : "Gerar novos códigos"}
            </button>
          </div>
        </form>
      )}

      {stage === "disable" && (
        <form onSubmit={handleDisable} className="space-y-4">
          <p className="text-xs text-slate-300">
            Para desativar, confirme a senha e um código do aplicativo (ou um código de recuperação).
          </p>
          <input
            type="password"
            required
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            placeholder="Senha atual"
            autoComplete="current-password"
            className={inputClass}
          />
          {codeInput()}
          <button
            type="button"
            onClick={() => {
              setUseRecoveryCode((current) => !current);
              setCode("");
            }}
            className="text-xs font-semibold text-sky-400 hover:underline"
          >
            {useRecoveryCode ? "Usar o código do aplicativo" : "Sem acesso ao celular? Usar código de recuperação"}
          </button>
          {error}
          <div className="flex justify-end gap-2">
            <button type="button" onClick={() => go("overview")} className="rounded-xl px-4 py-2 text-xs font-bold text-slate-400 hover:text-white">
              Cancelar
            </button>
            <button
              type="submit"
              disabled={submitting}
              className="rounded-xl bg-rose-600 px-5 py-2 text-xs font-extrabold text-white hover:bg-rose-500 disabled:opacity-60"
            >
              {submitting ? "Desativando…" : "Desativar 2FA"}
            </button>
          </div>
        </form>
      )}
    </div>
  );
}
