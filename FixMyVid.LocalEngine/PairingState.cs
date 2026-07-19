using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace FixMyVid.LocalEngine;

public sealed record PairingRequest(string Code, string? ClientName);
public sealed record PairingResponse(string ClientToken, string ClientName, DateTimeOffset ExpiresWhenEngineStops);

public sealed class PairingState
{
    private readonly string _pairingCode;
    private readonly ConcurrentDictionary<string, string> _clientTokens = new(StringComparer.Ordinal);
    private int _codeUsed;

    public PairingState(EngineOptions options) => _pairingCode = options.PairingCode;
    public int ClientCount => _clientTokens.Count;
    public bool PairingAvailable => Volatile.Read(ref _codeUsed) == 0;

    public bool TryExchange(PairingRequest request, out PairingResponse? response)
    {
        response = null;
        if (string.IsNullOrWhiteSpace(request.Code) || !FixedTimeEquals(request.Code.Trim(), _pairingCode)) return false;
        if (Interlocked.CompareExchange(ref _codeUsed, 1, 0) != 0) return false;
        var clientName = string.IsNullOrWhiteSpace(request.ClientName) ? "Browser client" : request.ClientName.Trim()[..Math.Min(request.ClientName.Trim().Length, 80)];
        var clientToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        _clientTokens[clientToken] = clientName;
        response = new PairingResponse(clientToken, clientName, DateTimeOffset.MaxValue);
        return true;
    }

    public bool IsClientToken(string token) => _clientTokens.ContainsKey(token);

    private static bool FixedTimeEquals(string left, string right)
    {
        var leftBytes = Encoding.UTF8.GetBytes(left);
        var rightBytes = Encoding.UTF8.GetBytes(right);
        return leftBytes.Length == rightBytes.Length && CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
    }
}
