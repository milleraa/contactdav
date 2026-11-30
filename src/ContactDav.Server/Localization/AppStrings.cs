namespace ContactDav.Server.Localization;

public enum AppLocale { Ru, En }

/// <summary>
/// Process-wide UI locale, set once from configuration (Ui:DefaultLocale, env Ui__DefaultLocale).
/// Applies to server-generated strings that must not depend on the requesting browser:
/// DAV collection display names, event summaries in generated ICS files (clients cache
/// events by UID+ETag, so a per-request language would cause constant resyncs),
/// and API validation messages. Web UI translations are handled client-side.
/// </summary>
public static class AppStrings
{
    public static AppLocale Locale { get; private set; } = AppLocale.Ru;

    public static void Configure(string? value)
    {
        Locale = value?.Trim().ToLowerInvariant() switch
        {
            "en" => AppLocale.En,
            _ => AppLocale.Ru,
        };
    }

    static bool Ru => Locale == AppLocale.Ru;

    public static string LocaleCode => Ru ? "ru" : "en";

    // --- DAV display names ---

    public static string ContactsDisplayName => Ru ? "Контакты" : "Contacts";

    public static string EventsDisplayName => Ru ? "Даты контактов" : "Contact dates";

    // --- event summaries ---

    public static string BirthdaySummary(string name) => Ru ? $"День рождения: {name}" : $"Birthday: {name}";

    public static string AnniversarySummary(string name) => Ru ? $"Годовщина: {name}" : $"Anniversary: {name}";

    public static string DefaultCustomDateLabel => Ru ? "Другое" : "Other";

    // --- API messages ---

    public static string DisplayNameRequired => Ru ? "displayName обязателен" : "displayName is required";

    public static string DisplayNameEmpty => Ru ? "displayName не может быть пустым" : "displayName cannot be empty";

    public static string InvalidRequestBody => Ru ? "некорректное тело запроса" : "invalid request body";

    public static string InvalidDate => Ru ? "некорректная дата" : "invalid date";

    public static string InvalidDateWithoutYear => Ru ? "некорректная дата без года" : "invalid date without year";

    public static string DuplicateStandardDates => Ru
        ? "Можно указать только один день рождения и одну годовщину"
        : "Only one birthday and one anniversary can be specified";

    public static string UnknownDateKind(string kind) =>
        Ru ? $"неизвестный тип даты: {kind}" : $"unknown date kind: {kind}";

    public static string PhotoDataUrlExpected => Ru
        ? "ожидается изображение JPEG, PNG, GIF, WebP или AVIF в формате data URL с base64"
        : "a base64 data URL for a JPEG, PNG, GIF, WebP or AVIF image is expected";

    public static string TokenNameRequired => Ru ? "имя токена обязательно" : "token name is required";

    public static string TokenNameInvalid => Ru
        ? "Имя токена не должно содержать двоеточие или управляющие символы"
        : "Token names cannot contain a colon or control characters";

    public static string TokenNameExists(string name) =>
        Ru ? $"токен с именем «{name}» уже существует" : $"a token named \"{name}\" already exists";

    public static string TokenManagementForbidden => Ru
        ? "токен не имеет права управлять другими токенами; войдите через OIDC или используйте учётную запись из конфигурации"
        : "an app token cannot manage other tokens; sign in via OIDC or use the configured admin account";
}
