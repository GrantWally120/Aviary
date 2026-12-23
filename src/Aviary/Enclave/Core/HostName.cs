// A copy, made by tools/enclave/sync.mjs. Change the original, never this file.
// body-sha256: 6c36bbfab1bdd48a2064bad09c7f643edbdadb7b0ca65fdef1df5eae3d67c34c
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace WallyFireWall.Core;

/// <summary>An address reduced to the host the layers judge. Held in memory for one check; never logged or stored.</summary>
public sealed record NormalizedHost(string Ascii, string Unicode, IPAddress? Ip, bool ObfuscatedNumeric, string? UserInfo)
{
    public bool IsIp => Ip is not null;
}

/// <summary>Turns whatever was typed or navigated to into a normalized host. Bad input returns false; nothing here throws.</summary>
public static class HostName
{
    public const int MaxInput = 2048;
    private static readonly IdnMapping Idn = new() { AllowUnassigned = false, UseStd3AsciiRules = false };

    public static bool TryParse(string? input, [NotNullWhen(true)] out NormalizedHost? host)
    {
        try { host = Parse(input); } catch (Exception) { host = null; }
        return host is not null;
    }

    private static NormalizedHost? Parse(string? input)
    {
        if (string.IsNullOrWhiteSpace(input) || input.Length > MaxInput) return null;
        var text = input.Trim();
        var scheme = text.IndexOf("://", StringComparison.Ordinal);
        if (scheme is > 0 and <= 12 && text.AsSpan(0, scheme).IndexOfAnyExcept("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789+-.") < 0) text = text[(scheme + 3)..];
        else if (text.StartsWith("//", StringComparison.Ordinal)) text = text[2..];
        var end = text.AsSpan().IndexOfAny("/?#\\");
        var authority = end < 0 ? text : text[..end];
        string? userInfo = null;
        var at = authority.LastIndexOf('@');
        if (at >= 0) { userInfo = authority[..at]; authority = authority[(at + 1)..]; }
        if (authority.Length == 0) return null;
        if (authority[0] == '[') return ParseIPv6(authority, userInfo);
        var colon = authority.LastIndexOf(':');
        if (colon >= 0)
        {
            var port = authority[(colon + 1)..];
            if (port.Length > 5 || !port.All(char.IsAsciiDigit)) return null;
            authority = authority[..colon];
        }
        if (authority.Contains('%')) authority = Uri.UnescapeDataString(authority);
        var host = authority.Replace('。', '.').Replace('．', '.').Replace('｡', '.').ToLowerInvariant().TrimEnd('.');
        if (host.Length == 0 || host[0] == '.' || host.Contains("..", StringComparison.Ordinal) || host.Any(c => c <= ' ' || c == ':' || c == '@')) return null;
        if (EndsInNumber(host))
        {
            if (!TryParseIPv4(host, out var v4, out var obfuscated)) return null;
            var canonical = v4.ToString();
            return new NormalizedHost(canonical, canonical, v4, obfuscated, userInfo);
        }
        string ascii;
        try { ascii = host.All(c => c < 128) ? host : Idn.GetAscii(host); } catch (ArgumentException) { return null; }
        if (!ValidName(ascii)) return null;
        var unicode = ascii;
        if (ascii.Contains("xn--", StringComparison.Ordinal)) { try { unicode = Idn.GetUnicode(ascii); } catch (ArgumentException) { } }
        return new NormalizedHost(ascii, unicode, null, false, userInfo);
    }

    private static NormalizedHost? ParseIPv6(string authority, string? userInfo)
    {
        var close = authority.IndexOf(']');
        if (close < 0) return null;
        var rest = authority[(close + 1)..];
        if (rest.Length > 0 && (rest[0] != ':' || rest.Length > 6 || !rest[1..].All(char.IsAsciiDigit))) return null;
        var inner = authority[1..close];
        if (inner.Contains('%') || !IPAddress.TryParse(inner, out var ip) || ip.AddressFamily != AddressFamily.InterNetworkV6) return null;
        var canonical = "[" + ip + "]";
        return new NormalizedHost(canonical, canonical, ip, false, userInfo);
    }

    private static bool ValidName(string ascii)
    {
        if (ascii.Length is 0 or > 253) return false;
        foreach (var label in ascii.Split('.'))
        {
            if (label.Length is 0 or > 63 || label[0] == '-' || label[^1] == '-') return false;
            foreach (var c in label) if (!(char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-' || c == '_')) return false;
        }
        return true;
    }

    // A host whose last label is a number (decimal, 0x hex or leading-zero octal) is an address, never a name: the same rule browsers use.
    private static bool EndsInNumber(string host)
    {
        var last = host[(host.LastIndexOf('.') + 1)..];
        if (last.Length == 0) return false;
        if (last.All(char.IsAsciiDigit)) return true;
        return last.Length >= 2 && last[0] == '0' && (last[1] == 'x') && last[2..].All(char.IsAsciiHexDigit);
    }

    /// <summary>inet_aton rules: 1 to 4 parts, each decimal, 0x hex or 0 octal, the last part filling the remaining bytes.</summary>
    internal static bool TryParseIPv4(string host, [NotNullWhen(true)] out IPAddress? address, out bool obfuscated)
    {
        address = null; obfuscated = false;
        var parts = host.Split('.');
        if (parts.Length is 0 or > 4) return false;
        var values = new ulong[parts.Length];
        var plain = parts.Length == 4;
        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i]; var radix = 10;
            if (part.Length == 0) return false;
            if (part.Length >= 2 && part[0] == '0' && part[1] == 'x') { radix = 16; part = part[2..]; plain = false; }
            else if (part.Length >= 2 && part[0] == '0') { radix = 8; part = part[1..]; plain = false; }
            if (part.Length > 12) return false;
            ulong value = 0;
            foreach (var c in part)
            {
                var digit = char.IsAsciiDigit(c) ? c - '0' : char.IsAsciiHexDigit(c) ? char.ToLowerInvariant(c) - 'a' + 10 : 99;
                if (digit >= radix) return false;
                value = value * (ulong)radix + (ulong)digit;
            }
            values[i] = value;
        }
        for (var i = 0; i < values.Length - 1; i++) if (values[i] > 255) return false;
        if (values[^1] >= 1UL << (8 * (5 - parts.Length))) return false;
        ulong packed = values[^1];
        for (var i = 0; i < values.Length - 1; i++) packed += values[i] << (8 * (3 - i));
        address = new IPAddress(new[] { (byte)(packed >> 24), (byte)(packed >> 16), (byte)(packed >> 8), (byte)packed });
        obfuscated = !plain;
        return true;
    }

    public static string[] Labels(string ascii) => ascii.Split('.');

    /// <summary>Loopback, private, link-local and similar: addresses people legitimately use on their own network.</summary>
    public static bool IsLocalAddress(IPAddress ip)
    {
        if (IPAddress.IsLoopback(ip)) return true;
        if (ip.AddressFamily == AddressFamily.InterNetworkV6) return ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6UniqueLocal || ip.Equals(IPAddress.IPv6None) || ip.Equals(IPAddress.IPv6Any);
        var b = ip.GetAddressBytes();
        return b[0] == 10 || b[0] == 0 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254) || (b[0] == 100 && b[1] is >= 64 and <= 127);
    }

    /// <summary>Names that only mean something on one machine or network (localhost, .local, .test and single labels).</summary>
    public static bool IsLocalName(string ascii) =>
        !ascii.Contains('.') || ascii.EndsWith(".localhost", StringComparison.Ordinal) || ascii.EndsWith(".local", StringComparison.Ordinal) || ascii.EndsWith(".test", StringComparison.Ordinal)
        || ascii.EndsWith(".internal", StringComparison.Ordinal) || ascii.EndsWith(".lan", StringComparison.Ordinal) || ascii.EndsWith(".home.arpa", StringComparison.Ordinal) || ascii.EndsWith(".invalid", StringComparison.Ordinal);
}
