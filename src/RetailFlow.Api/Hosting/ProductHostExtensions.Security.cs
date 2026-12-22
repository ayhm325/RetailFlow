using RetailFlow.Api.Auth;

namespace RetailFlow.Api.Hosting;

public static partial class ProductHostExtensions
{
    private static bool IsSensitiveRecoveryPath(PathString path)
    {
        var value = path.Value?.TrimEnd('/');
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        if (value.Equals("/platform/confirm-email", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("/platform/reset-password", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var segments = value.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.Length == 3 &&
               (segments[0].Equals("s", StringComparison.OrdinalIgnoreCase) ||
                segments[0].Equals("stores", StringComparison.OrdinalIgnoreCase)) &&
               (segments[2].Equals("confirm-email", StringComparison.OrdinalIgnoreCase) ||
                segments[2].Equals("reset-password", StringComparison.OrdinalIgnoreCase));
    }

    private static bool RequiresPreAuthCsrfMarker(PathString path)
    {
        var value = path.Value ?? string.Empty;
        return value.EndsWith("/auth/mfa/enroll/setup", StringComparison.OrdinalIgnoreCase) ||
               value.EndsWith("/auth/mfa/cancel", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsPreAuthMfaCsrfTarget(HttpContext context) =>
        context.GetEndpoint()?.Metadata.GetMetadata<PreAuthMfaCsrfMetadata>() is not null;

    private static bool IsStrictSameOriginRequest(HttpRequest request)
    {
        var secFetchSite = request.Headers["Sec-Fetch-Site"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(secFetchSite))
        {
            if (!string.Equals(secFetchSite, "same-origin", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            // When Fetch Metadata confirms same-origin, still verify Origin/Referer if supplied.
            var presentOriginOrReferer = GetOriginOrReferer(request);
            return string.IsNullOrWhiteSpace(presentOriginOrReferer) || MatchesRequestOrigin(request, presentOriginOrReferer);
        }

        // Fallback when Sec-Fetch-Site is absent: require an explicit Origin or Referer matching request origin.
        var sourceHeader = GetOriginOrReferer(request);
        return !string.IsNullOrWhiteSpace(sourceHeader) && MatchesRequestOrigin(request, sourceHeader);
    }

    private static string? GetOriginOrReferer(HttpRequest request)
    {
        var origin = request.Headers.Origin.FirstOrDefault();
        return !string.IsNullOrWhiteSpace(origin)
            ? origin
            : request.Headers.Referer.FirstOrDefault();
    }

    private static bool MatchesRequestOrigin(HttpRequest request, string headerValue)
    {
        if (!Uri.TryCreate(headerValue, UriKind.Absolute, out var sourceUri))
        {
            return false;
        }

        var expectedPort = request.Host.Port ?? (string.Equals(request.Scheme, "https", StringComparison.OrdinalIgnoreCase) ? 443 : 80);
        return string.Equals(sourceUri.Scheme, request.Scheme, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(sourceUri.Host, request.Host.Host, StringComparison.OrdinalIgnoreCase) &&
               sourceUri.Port == expectedPort;
    }

    private static bool IsSameOriginIfPresent(HttpRequest request)
    {
        var secFetchSite = request.Headers["Sec-Fetch-Site"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(secFetchSite) &&
            !string.Equals(secFetchSite, "same-origin", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(secFetchSite, "none", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var headerValue = GetOriginOrReferer(request);
        if (string.IsNullOrWhiteSpace(headerValue))
        {
            return true;
        }

        return MatchesRequestOrigin(request, headerValue);
    }

    private static bool IsSensitiveAuthPath(PathString path)
    {
        var value = path.Value ?? string.Empty;
        return value.Contains("/auth/login", StringComparison.OrdinalIgnoreCase) ||
               value.Contains("/auth/register", StringComparison.OrdinalIgnoreCase) ||
               value.Contains("/auth/accept-invitation", StringComparison.OrdinalIgnoreCase) ||
               value.Contains("/auth/forgot-password", StringComparison.OrdinalIgnoreCase) ||
               value.Contains("/auth/reset-password", StringComparison.OrdinalIgnoreCase) ||
               value.Contains("/auth/confirm-email", StringComparison.OrdinalIgnoreCase) ||
               value.Contains("/auth/resend-confirmation", StringComparison.OrdinalIgnoreCase) ||
               value.Contains("/auth/2fa/", StringComparison.OrdinalIgnoreCase) ||
               value.Contains("/auth/mfa/", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsStaticOrSpaAssetRequest(HttpRequest request)
    {
        if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method))
        {
            return false;
        }

        var path = request.Path;
        return !path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase) &&
               !path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase) &&
               !path.StartsWithSegments("/openapi", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsPublicCatalogReadPath(HttpRequest request)
    {
        if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method))
        {
            return false;
        }

        var value = request.Path.Value?.TrimEnd('/');
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        var segments = value.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 3 ||
            !segments[0].Equals("api", StringComparison.OrdinalIgnoreCase) ||
            !segments[1].Equals("stores", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (segments.Length == 3)
        {
            return true;
        }

        return segments[3].Equals("catalog", StringComparison.OrdinalIgnoreCase) ||
               (segments.Length == 4 && segments[3].Equals("delivery-zones", StringComparison.OrdinalIgnoreCase));
    }

    private sealed class BoundedRequestBodyStream(Stream inner, long maxBytes) : Stream
    {
        private long _bytesRead;

        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => false;
        public override long Length => inner.Length;
        public override long Position
        {
            get => inner.Position;
            set => inner.Position = value;
        }

        public override void Flush() => inner.Flush();
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = inner.Read(buffer, offset, count);
            TrackBytes(read);
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            var read = inner.Read(buffer);
            TrackBytes(read);
            return read;
        }

        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            var read = await inner.ReadAsync(buffer.AsMemory(offset, count), cancellationToken);
            TrackBytes(read);
            return read;
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = await inner.ReadAsync(buffer, cancellationToken);
            TrackBytes(read);
            return read;
        }

        private void TrackBytes(int read)
        {
            if (read > 0)
            {
                _bytesRead += read;
                if (_bytesRead > maxBytes)
                {
                    throw new Microsoft.AspNetCore.Http.BadHttpRequestException(
                        "The request payload exceeds the maximum allowed size.",
                        StatusCodes.Status413PayloadTooLarge);
                }
            }
        }
    }
}
