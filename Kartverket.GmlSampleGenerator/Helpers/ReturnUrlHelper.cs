using System;

namespace Kartverket.GmlSampleGenerator.Helpers
{
    /// <summary>
    /// Validates returnUrl values to prevent open redirects.
    /// </summary>
    public static class ReturnUrlHelper
    {
        /// <summary>
        /// Returns a normalized URL that is safe to redirect to, or null if the URL
        /// points to another site. Accepts app-relative paths ("/foo") and absolute
        /// http/https URLs whose host exactly matches the current request's host.
        /// </summary>
        public static string GetSafeReturnUrl(string returnUrl, Uri requestUrl)
        {
            if (string.IsNullOrWhiteSpace(returnUrl) || requestUrl == null)
                return null;

            returnUrl = returnUrl.Trim();

            foreach (var c in returnUrl)
            {
                if (char.IsControl(c))
                    return null;
            }

            if (IsLocalPath(returnUrl))
                return returnUrl;

            Uri uri;
            if (!Uri.TryCreate(returnUrl, UriKind.Absolute, out uri))
                return null;

            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
                return null;

            if (!string.Equals(uri.Host, requestUrl.Host, StringComparison.OrdinalIgnoreCase))
                return null;

            // Return the parsed form so the browser gets exactly what was validated.
            return uri.AbsoluteUri;
        }

        // Same rules as UrlHelper.IsLocalUrl: "/path" or "~/path", but not "//host" or "/\host".
        private static bool IsLocalPath(string url)
        {
            if (url[0] == '/')
                return url.Length == 1 || (url[1] != '/' && url[1] != '\\');

            if (url.Length > 1 && url[0] == '~' && url[1] == '/')
                return url.Length == 2 || (url[2] != '/' && url[2] != '\\');

            return false;
        }
    }
}
