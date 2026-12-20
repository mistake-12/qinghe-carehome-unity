using System;

namespace QingHeCareHome.Bridge
{
    internal static class LocalBridgeEndpoint
    {
        internal static Uri Validate(string url, string scheme)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var endpoint) || endpoint.Scheme != scheme ||
                endpoint.Host != "127.0.0.1" || !string.IsNullOrEmpty(endpoint.UserInfo) || !string.IsNullOrEmpty(endpoint.Query) ||
                !string.IsNullOrEmpty(endpoint.Fragment)) throw new ArgumentException("Expected a loopback bridge endpoint.");
            return endpoint;
        }
    }
}
