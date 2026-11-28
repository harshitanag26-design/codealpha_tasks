using System.Security.Cryptography;
using System.Text;

namespace SqlInjectionLeakDetector.Services;

public class Aes256VaultCryptoService
{
    private readonly byte[] _encKey;
    private readonly byte[] _macKey;

    public Aes256VaultCryptoService(string keyDirectory)
    {
        Directory.CreateDirectory(keyDirectory);
        var keyFile = Path.Combine(keyDirectory, "vault_aes256.key");

        byte[] masterMaterial;
        if (File.Exists(keyFile))
        {
            masterMaterial = Convert.FromBase64String(File.ReadAllText(keyFile).Trim());
        }
        else
        {
            masterMaterial = RandomNumberGenerator.GetBytes(64); // 32B AES-256 + 32B HMAC-SHA256
            File.WriteAllText(keyFile, Convert.ToBase64String(masterMaterial));
        }

        _encKey = masterMaterial[..32];
        _macKey = masterMaterial[32..64];
    }

    public string EncryptAes256(string plaintext)
    {
        if (string.IsNullOrEmpty(plaintext)) return string.Empty;

        using var aes = Aes.Create();
        aes.KeySize = 256;
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;
        aes.Key = _encKey;
        aes.GenerateIV();

        using var encryptor = aes.CreateEncryptor();
        var plainBytes = Encoding.UTF8.GetBytes(plaintext);
        var cipherBytes = encryptor.TransformFinalBlock(plainBytes, 0, plainBytes.Length);

        var ivAndCipher = new byte[aes.IV.Length + cipherBytes.Length];
        Buffer.BlockCopy(aes.IV, 0, ivAndCipher, 0, aes.IV.Length);
        Buffer.BlockCopy(cipherBytes, 0, ivAndCipher, aes.IV.Length, cipherBytes.Length);

        var mac = HMACSHA256.HashData(_macKey, ivAndCipher);
        return $"AES256v1:{Convert.ToBase64String(aes.IV)}:{Convert.ToBase64String(cipherBytes)}:{Convert.ToBase64String(mac)}";
    }

    public string DecryptAes256(string token)
    {
        if (string.IsNullOrWhiteSpace(token)) return string.Empty;
        var parts = token.Split(':');
        if (parts.Length != 4 || parts[0] != "AES256v1")
            throw new CryptographicException("Invalid AES-256 ciphertext envelope.");

        var iv = Convert.FromBase64String(parts[1]);
        var cipherBytes = Convert.FromBase64String(parts[2]);
        var expectedMac = Convert.FromBase64String(parts[3]);

        var ivAndCipher = new byte[iv.Length + cipherBytes.Length];
        Buffer.BlockCopy(iv, 0, ivAndCipher, 0, iv.Length);
        Buffer.BlockCopy(cipherBytes, 0, ivAndCipher, iv.Length, cipherBytes.Length);

        var actualMac = HMACSHA256.HashData(_macKey, ivAndCipher);
        if (!CryptographicOperations.FixedTimeEquals(actualMac, expectedMac))
            throw new CryptographicException("HMAC integrity check failed — ciphertext tampered.");

        using var aes = Aes.Create();
        aes.KeySize = 256;
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;
        aes.Key = _encKey;
        aes.IV = iv;

        using var decryptor = aes.CreateDecryptor();
        var plainBytes = decryptor.TransformFinalBlock(cipherBytes, 0, cipherBytes.Length);
        return Encoding.UTF8.GetString(plainBytes);
    }

    public string HashPasswordPbkdf2(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32);
        return $"PBKDF2:{Convert.ToBase64String(salt)}:{Convert.ToBase64String(hash)}";
    }

    public string SignCapabilityPayload(string payloadJson)
    {
        var payloadBytes = Encoding.UTF8.GetBytes(payloadJson);
        var sig = HMACSHA256.HashData(_macKey, payloadBytes);
        return $"{Base64UrlEncode(payloadBytes)}.{Base64UrlEncode(sig)}";
    }

    public bool VerifyCapabilitySignature(string tokenBody, out string payloadJson)
    {
        payloadJson = string.Empty;
        var dotIdx = tokenBody.IndexOf('.');
        if (dotIdx <= 0) return false;

        var rawPayload = tokenBody[..dotIdx];
        var rawSig = tokenBody[(dotIdx + 1)..];
        try
        {
            var payloadBytes = Base64UrlDecode(rawPayload);
            var sigBytes = Base64UrlDecode(rawSig);
            var expected = HMACSHA256.HashData(_macKey, payloadBytes);
            if (!CryptographicOperations.FixedTimeEquals(sigBytes, expected))
                return false;

            payloadJson = Encoding.UTF8.GetString(payloadBytes);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string Base64UrlEncode(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Base64UrlDecode(string input)
    {
        var s = input.Replace('-', '+').Replace('_', '/');
        switch (s.Length % 4)
        {
            case 2: s += "=="; break;
            case 3: s += "="; break;
        }
        return Convert.FromBase64String(s);
    }
}
