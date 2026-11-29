import type { Metadata } from "next";
import { PasswordResetForm } from "@/components/password-reset-form";

export const metadata: Metadata = {
  title: "Redefinir senha | ON FIRE",
  description: "Escolha uma nova senha para acessar sua conta ON FIRE.",
};

interface ResetPasswordSearchParams {
  email?: string | string[];
  token?: string | string[];
}

export default async function ResetPasswordPage({
  searchParams,
}: {
  searchParams: Promise<ResetPasswordSearchParams>;
}) {
  const params = await searchParams;

  return (
    <div className="mx-auto max-w-xl py-8">
      <PasswordResetForm
        email={typeof params.email === "string" ? params.email : ""}
        token={typeof params.token === "string" ? params.token : ""}
      />
    </div>
  );
}
