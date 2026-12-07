import type { PixKeyType } from "@/lib/platform-types";

/** Input masks for Brazilian documents, phones and money. They format while typing and accept pasted values. */

const onlyDigits = (value: string) => value.replace(/\D/g, "");

/** Applies a pattern where each "0" takes the next character; stops at the last typed character. */
function applyPattern(chars: string, pattern: string): string {
  let out = "";
  let index = 0;
  for (const char of pattern) {
    if (index >= chars.length) break;
    if (char === "0") {
      out += chars[index++];
    } else {
      out += char;
    }
  }
  return out;
}

/** CNPJ characters: since July 2026 the first 12 may be letters (A-Z); the 2 check digits are always numeric. */
function cnpjChars(value: string): string {
  let out = "";
  for (const char of value.toUpperCase()) {
    if (out.length < 12 ? /[0-9A-Z]/.test(char) : /[0-9]/.test(char)) {
      out += char;
    }
    if (out.length === 14) break;
  }
  return out;
}

export function maskCpf(value: string): string {
  return applyPattern(onlyDigits(value).slice(0, 11), "000.000.000-00");
}

/** Numeric (11.222.333/0001-81) and alphanumeric (12.ABC.345/01DE-35) CNPJs. */
export function maskCnpj(value: string): string {
  return applyPattern(cnpjChars(value), "00.000.000/0000-00");
}

/** Brazilian phone with DDD: (11) 91234-5678 for mobiles, (11) 1234-5678 for landlines. Drops a pasted +55. */
export function maskPhone(value: string): string {
  let digits = onlyDigits(value);
  if (digits.startsWith("55") && digits.length >= 12) {
    digits = digits.slice(2);
  }
  digits = digits.slice(0, 11);
  return applyPattern(digits, digits.length <= 10 ? "(00) 0000-0000" : "(00) 00000-0000");
}

/** Random (EVP) key: hexadecimal grouped 8-4-4-4-12. */
export function maskRandomKey(value: string): string {
  const hex = value.toLowerCase().replace(/[^0-9a-f]/g, "").slice(0, 32);
  const groups = [8, 4, 4, 4, 12];
  const parts: string[] = [];
  let start = 0;
  for (const size of groups) {
    if (start >= hex.length) break;
    parts.push(hex.slice(start, start + size));
    start += size;
  }
  return parts.join("-");
}

export function maskEmail(value: string): string {
  return value.replace(/\s/g, "").toLowerCase().slice(0, 77);
}

export function maskPixKey(type: PixKeyType, value: string): string {
  switch (type) {
    case "CPF":
      return maskCpf(value);
    case "CNPJ":
      return maskCnpj(value);
    case "PHONE":
      return maskPhone(value);
    case "RANDOM":
      return maskRandomKey(value);
    default:
      return maskEmail(value);
  }
}

function isValidCpf(digits: string): boolean {
  if (digits.length !== 11 || /^(\d)\1+$/.test(digits)) return false;
  const check = (length: number) => {
    let sum = 0;
    for (let i = 0; i < length; i++) sum += Number(digits[i]) * (length + 1 - i);
    const remainder = (sum * 10) % 11;
    return remainder === 10 ? 0 : remainder;
  };
  return check(9) === Number(digits[9]) && check(10) === Number(digits[10]);
}

function isValidCnpj(cnpj: string): boolean {
  if (!/^[0-9A-Z]{12}[0-9]{2}$/.test(cnpj) || /^(.)\1+$/.test(cnpj)) return false;
  // Official rule: each character is worth its ASCII code minus 48 ("0"-"9" = 0-9, "A" = 17, "Z" = 42).
  const value = (i: number) => cnpj.charCodeAt(i) - 48;
  const check = (weights: number[]) => {
    const sum = weights.reduce((total, weight, i) => total + value(i) * weight, 0);
    const remainder = sum % 11;
    return remainder < 2 ? 0 : 11 - remainder;
  };
  return (
    check([5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2]) === value(12) &&
    check([6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2]) === value(13)
  );
}

/** Same rules as the API (PixKey.Normalize): returns an error message, or null when the key looks valid. */
export function validatePixKey(type: PixKeyType, value: string): string | null {
  const digits = onlyDigits(value);
  switch (type) {
    case "CPF":
      return isValidCpf(digits) ? null : "CPF inválido. Confira os 11 dígitos.";
    case "CNPJ":
      return isValidCnpj(cnpjChars(value)) ? null : "CNPJ inválido. Confira os 14 caracteres.";
    case "PHONE":
      return /^[1-9]\d{9,10}$/.test(digits) ? null : "Celular inválido. Informe DDD e número, ex.: (11) 91234-5678.";
    case "RANDOM":
      return /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/.test(value) ? null : "Chave aleatória incompleta.";
    default:
      return /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(value) ? null : "E-mail inválido.";
  }
}

const brlNumber = new Intl.NumberFormat("pt-BR", { minimumFractionDigits: 2, maximumFractionDigits: 2 });

/**
 * Money typed as in bank apps: digits fill from the cents ("5" → "0,05", "5000" → "50,00").
 * Returns "" when there is nothing typed, so the placeholder shows.
 */
export function maskBrlAmount(value: string, maxCents = 99_999_999): string {
  const digits = onlyDigits(value).replace(/^0+/, "");
  if (digits.length === 0) return "";
  const cents = Math.min(Number(digits.slice(0, 10)), maxCents);
  return brlNumber.format(cents / 100);
}

/** Formats cents for an amount field that uses {@link maskBrlAmount}. */
export function centsToBrlInput(cents: number): string {
  return brlNumber.format(cents / 100);
}
