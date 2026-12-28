using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;

namespace Kartverket.GmlSampleGenerator.Helpers
{
    /// <summary>
    /// Thrown when a user supplied XSD URL is rejected or cannot be downloaded.
    /// The message is safe to show to the user.
    /// </summary>
    public class XsdDownloadException : Exception
    {
        public XsdDownloadException(string message) : base(message) { }
    }

    /// <summary>
    /// Downloads an XSD from a user supplied URL while protecting against SSRF:
    /// only http/https on standard ports, no hosts that resolve to private/internal
    /// addresses, every redirect hop is re-validated, and size and time are capped.
    /// </summary>
    public static class SafeXsdDownloader
    {
        public const long MaxBytes = 10 * 1024 * 1024; // 10 MB
        private const int MaxRedirects = 5;
        private const int TimeoutMs = 15000;

        public static MemoryStream Download(string url)
        {
            Uri uri;
            if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri))
                throw new XsdDownloadException("Ugyldig URL.");

            for (int hop = 0; hop <= MaxRedirects; hop++)
            {
                EnsureAllowed(uri);

                var request = (HttpWebRequest)WebRequest.Create(uri);
                request.Method = "GET";
                request.AllowAutoRedirect = false;
                request.Timeout = TimeoutMs;
                request.ReadWriteTimeout = TimeoutMs;

                HttpWebResponse response;
                try
                {
                    response = (HttpWebResponse)request.GetResponse();
                }
                catch (WebException ex) when (ex.Response is HttpWebResponse)
                {
                    response = (HttpWebResponse)ex.Response;
                }
                catch (WebException)
                {
                    throw new XsdDownloadException("Kunne ikke hente filen fra URL.");
                }

                using (response)
                {
                    int status = (int)response.StatusCode;

                    if (status >= 300 && status < 400)
                    {
                        var location = response.Headers[HttpResponseHeader.Location];
                        Uri next;
                        if (string.IsNullOrEmpty(location) || !Uri.TryCreate(uri, location, out next))
                            throw new XsdDownloadException("Kunne ikke hente filen fra URL.");
                        uri = next;
                        continue;
                    }

                    if (response.StatusCode != HttpStatusCode.OK)
                        throw new XsdDownloadException("Kunne ikke hente filen fra URL (HTTP " + status + ").");

                    if (response.ContentLength > MaxBytes)
                        throw new XsdDownloadException("Filen er for stor (maks 10 MB).");

                    return ReadWithLimit(response);
                }
            }

            throw new XsdDownloadException("For mange videresendinger.");
        }

        private static MemoryStream ReadWithLimit(HttpWebResponse response)
        {
            var result = new MemoryStream();
            using (var stream = response.GetResponseStream())
            {
                var buffer = new byte[81920];
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (result.Length + read > MaxBytes)
                        throw new XsdDownloadException("Filen er for stor (maks 10 MB).");
                    result.Write(buffer, 0, read);
                }
            }
            result.Position = 0;
            return result;
        }

        private static void EnsureAllowed(Uri uri)
        {
            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
                throw new XsdDownloadException("Kun http og https er tillatt.");

            if (!uri.IsDefaultPort)
                throw new XsdDownloadException("URL er ikke tillatt.");

            IPAddress[] addresses;
            try
            {
                IPAddress literal;
                addresses = IPAddress.TryParse(uri.DnsSafeHost, out literal)
                    ? new[] { literal }
                    : Dns.GetHostAddresses(uri.DnsSafeHost);
            }
            catch (SocketException)
            {
                throw new XsdDownloadException("Kunne ikke slå opp vertsnavnet.");
            }

            if (addresses.Length == 0 || addresses.Any(a => !IsPublicAddress(a)))
                throw new XsdDownloadException("URL er ikke tillatt.");
        }

        internal static bool IsPublicAddress(IPAddress address)
        {
            if (address.AddressFamily == AddressFamily.InterNetworkV6 && address.IsIPv4MappedToIPv6)
                address = address.MapToIPv4();

            var b = address.GetAddressBytes();

            if (address.AddressFamily == AddressFamily.InterNetwork)
            {
                if (b[0] == 0) return false;                                   // 0.0.0.0/8
                if (b[0] == 10) return false;                                  // 10.0.0.0/8
                if (b[0] == 100 && (b[1] & 0xC0) == 64) return false;          // 100.64.0.0/10 (CGNAT)
                if (b[0] == 127) return false;                                 // loopback
                if (b[0] == 169 && b[1] == 254) return false;                  // link-local / cloud metadata
                if (b[0] == 172 && (b[1] & 0xF0) == 16) return false;          // 172.16.0.0/12
                if (b[0] == 192 && b[1] == 0 && b[2] == 0) return false;       // 192.0.0.0/24
                if (b[0] == 192 && b[1] == 168) return false;                  // 192.168.0.0/16
                if (b[0] == 198 && (b[1] & 0xFE) == 18) return false;          // 198.18.0.0/15
                if (b[0] >= 224) return false;                                 // multicast, reserved, broadcast
                return true;
            }

            if (address.AddressFamily == AddressFamily.InterNetworkV6)
            {
                if (IPAddress.IPv6Any.Equals(address) || IPAddress.IPv6Loopback.Equals(address)) return false;
                if (address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast) return false;
                if ((b[0] & 0xFE) == 0xFC) return false;                       // fc00::/7 unique local
                // ::/96 (IPv4-compatible) and 64:ff9b::/96 (NAT64) embed an IPv4 address
                bool ipv4Compatible = b.Take(12).All(x => x == 0);
                bool nat64 = b[0] == 0x00 && b[1] == 0x64 && b[2] == 0xff && b[3] == 0x9b && b.Skip(4).Take(8).All(x => x == 0);
                if (ipv4Compatible || nat64)
                    return IsPublicAddress(new IPAddress(b.Skip(12).ToArray()));
                return true;
            }

            return false;
        }
    }
}
