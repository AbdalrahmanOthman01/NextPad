using System.Security.Cryptography;
using System.Text;

namespace NextPad.Core.Security;

public static class PairingAuthenticator
{
    public static string GeneratePairingPin()
    {
        var value = RandomNumberGenerator.GetInt32(0, 1_000_000);
        return value.ToString("D6");
    }

    public static string GenerateChallengeHex(int byteLength = 32)
    {
        var bytes = RandomNumberGenerator.GetBytes(byteLength);
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    public static string GenerateDeviceToken(int byteLength = 32)
    {
        var bytes = RandomNumberGenerator.GetBytes(byteLength);
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    public static string ComputeProofHex(string secret, string challengeHex)
    {
        if (string.IsNullOrEmpty(secret)) throw new ArgumentException("Secret is required.", nameof(secret));
        if (string.IsNullOrEmpty(challengeHex)) throw new ArgumentException("Challenge is required.", nameof(challengeHex));

        var keyBytes = Encoding.UTF8.GetBytes(secret);
        var dataBytes = Encoding.UTF8.GetBytes(challengeHex);
        var hash = HMACSHA256.HashData(keyBytes, dataBytes);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static bool VerifyProof(string secret, string challengeHex, string providedProofHex)
    {
        if (string.IsNullOrWhiteSpace(secret) ||
            string.IsNullOrWhiteSpace(challengeHex) ||
            string.IsNullOrWhiteSpace(providedProofHex))
        {
            return false;
        }

        try
        {
            var expectedHex = ComputeProofHex(secret, challengeHex);
            var expectedBytes = Convert.FromHexString(expectedHex);
            var providedBytes = Convert.FromHexString(providedProofHex.Trim());
            return expectedBytes.Length == providedBytes.Length &&
                   CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
