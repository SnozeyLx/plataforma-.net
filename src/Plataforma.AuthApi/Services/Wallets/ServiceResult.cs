namespace Plataforma.AuthApi.Services.Wallets;

/// <summary>Outcome categories of wallet and market operations, mapped to HTTP status codes by the endpoints.</summary>
public enum ServiceResultStatus
{
    /// <summary>200.</summary>
    Ok,

    /// <summary>201.</summary>
    Created,

    /// <summary>404.</summary>
    NotFound,

    /// <summary>400.</summary>
    ValidationFailed,

    /// <summary>402: the wallet balance does not cover the operation.</summary>
    InsufficientFunds,

    /// <summary>409: the state changed (sold, already owned...).</summary>
    Conflict,

    /// <summary>403.</summary>
    Forbidden,

    /// <summary>503: a feature is disabled or not configured.</summary>
    Unavailable,

    /// <summary>502: the payment provider failed.</summary>
    ProviderError
}

/// <summary>Result of a wallet or market operation.</summary>
public sealed record ServiceResult<T>(ServiceResultStatus Status, T? Value = default, string? Error = null)
{
    /// <summary>Creates a 200 result.</summary>
    public static ServiceResult<T> Ok(T value) => new(ServiceResultStatus.Ok, value);

    /// <summary>Creates a 201 result.</summary>
    public static ServiceResult<T> Created(T value) => new(ServiceResultStatus.Created, value);

    /// <summary>Creates a failed result.</summary>
    public static ServiceResult<T> Fail(ServiceResultStatus status, string error) => new(status, default, error);
}
