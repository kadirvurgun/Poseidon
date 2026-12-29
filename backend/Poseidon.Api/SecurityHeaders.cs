namespace Poseidon.Api;

// SEC-HARDENING-20261225 (old AUTH-L01): browser isolation headers for API responses. The SPA's own document policy is set by
// the edge (infra/uat/caddy/Caddyfile); these apply to what the API host itself returns.
public static class SecurityHeaders
{
    public const string ApiContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
    public const string ApiPermissionsPolicy = "camera=(), microphone=(), geolocation=(), payment=(), usb=()";

    public static void ApplyApi(IHeaderDictionary headers)
    {
        headers.ContentSecurityPolicy = ApiContentSecurityPolicy;
        headers["Cross-Origin-Opener-Policy"] = "same-origin";
        headers["Cross-Origin-Resource-Policy"] = "same-origin";
        headers["Permissions-Policy"] = ApiPermissionsPolicy;
        headers.XFrameOptions = "DENY";
    }
}
