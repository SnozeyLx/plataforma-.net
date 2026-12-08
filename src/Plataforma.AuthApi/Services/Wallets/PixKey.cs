using System.Net.Mail;

namespace Plataforma.AuthApi.Services.Wallets;

/// <summary>
/// Validates and normalizes Pix keys to the format Woovi expects for <c>destinationAlias</c>.
/// </summary>
public static class PixKey
{
    /// <summary>Key types accepted by Woovi's <c>destinationAliasType</c>.</summary>
    public static readonly IReadOnlySet<string> Types = new HashSet<string>(StringComparer.Ordinal)
    {
        "CPF", "CNPJ", "EMAIL", "PHONE", "RANDOM"
    };

    /// <summary>
    /// Normalizes a key. Returns <c>null</c> and an error message when the key is invalid for its type.
    /// </summary>
    public static (string? Key, string? Type, string? Error) Normalize(string? rawType, string? rawKey)
    {
        var type = rawType?.Trim().ToUpperInvariant() ?? string.Empty;
        var key = rawKey?.Trim() ?? string.Empty;
        if (!Types.Contains(type))
        {
            return (null, null, "Tipo de chave Pix inválido. Use CPF, CNPJ, EMAIL, PHONE ou RANDOM.");
        }

        if (key.Length is 0 or > 77)
        {
            return (null, null, "Informe a chave Pix.");
        }

        var digits = new string(key.Where(char.IsAsciiDigit).ToArray());
        return type switch
        {
            "CPF" => IsValidCpf(digits) ? (digits, type, null) : (null, null, "CPF inválido."),
            "CNPJ" => NormalizeCnpj(key) is { } cnpj ? (cnpj, type, null) : (null, null, "CNPJ inválido."),
            "EMAIL" => IsValidEmail(key) ? (key.ToLowerInvariant(), type, null) : (null, null, "E-mail inválido."),
            "PHONE" => NormalizePhone(digits) is { } phone ? (phone, type, null) : (null, null, "Telefone inválido. Use DDD e número, ex.: 11912345678."),
            _ => Guid.TryParse(key, out var random) ? (random.ToString("D"), type, null) : (null, null, "Chave aleatória inválida.")
        };
    }

    /// <summary>
    /// Hides most of the key for display to the player.
    /// </summary>
    public static string Mask(string type, string key) => type switch
    {
        "CPF" when key.Length == 11 => $"***.{key[3..6]}.{key[6..9]}-**",
        "CNPJ" when key.Length == 14 => $"{key[..2]}.***.***/{key[8..12]}-**",
        "EMAIL" when key.IndexOf('@') is > 0 and var at => $"{key[0]}***{key[at..]}",
        "PHONE" when key.Length >= 4 => $"+55 ** *****-{key[^4..]}",
        _ when key.Length > 4 => $"****{key[^4..]}",
        _ => "****"
    };

    private static string? NormalizePhone(string digits)
    {
        if (digits.StartsWith("55", StringComparison.Ordinal) && digits.Length is 12 or 13)
        {
            digits = digits[2..];
        }

        return digits.Length is 10 or 11 && digits[0] != '0' ? $"+55{digits}" : null;
    }

    private static bool IsValidEmail(string value)
    {
        if (value.Length > 77 || value.Contains(' ', StringComparison.Ordinal))
        {
            return false;
        }

        return MailAddress.TryCreate(value, out var address)
            && string.Equals(address.Address, value, StringComparison.OrdinalIgnoreCase)
            && address.Host.Contains('.', StringComparison.Ordinal);
    }

    private static bool IsValidCpf(string cpf)
    {
        if (cpf.Length != 11 || cpf.Distinct().Count() == 1)
        {
            return false;
        }

        return CheckDigit(cpf, 9, 10) == cpf[9] - '0' && CheckDigit(cpf, 10, 11) == cpf[10] - '0';

        static int CheckDigit(string value, int length, int startWeight)
        {
            var sum = 0;
            for (var i = 0; i < length; i++)
            {
                sum += (value[i] - '0') * (startWeight - i);
            }

            var remainder = sum * 10 % 11;
            return remainder == 10 ? 0 : remainder;
        }
    }

    /// <summary>
    /// Keeps letters and digits, upper-cased. Since July 2026 the Receita Federal also issues alphanumeric CNPJs:
    /// the first 12 characters may be A-Z or 0-9, the two check digits stay numeric. Numeric CNPJs are unchanged.
    /// </summary>
    private static string? NormalizeCnpj(string key)
    {
        var cnpj = new string(key.Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        return IsValidCnpj(cnpj) ? cnpj : null;
    }

    private static bool IsValidCnpj(string cnpj)
    {
        if (cnpj.Length != 14
            || !cnpj[..12].All(c => char.IsAsciiDigit(c) || char.IsAsciiLetterUpper(c))
            || !char.IsAsciiDigit(cnpj[12])
            || !char.IsAsciiDigit(cnpj[13])
            || cnpj.Distinct().Count() == 1)
        {
            return false;
        }

        int[] first = [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];
        int[] second = [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];
        return CheckDigit(cnpj, first) == cnpj[12] - '0' && CheckDigit(cnpj, second) == cnpj[13] - '0';

        static int CheckDigit(string value, int[] weights)
        {
            var sum = 0;
            for (var i = 0; i < weights.Length; i++)
            {
                // Official rule: each character is worth its ASCII code minus 48 ('0'-'9' = 0-9, 'A' = 17, 'Z' = 42).
                sum += (value[i] - '0') * weights[i];
            }

            var remainder = sum % 11;
            return remainder < 2 ? 0 : 11 - remainder;
        }
    }
}
