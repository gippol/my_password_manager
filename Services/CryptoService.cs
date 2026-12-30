using System;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace PasswordManager.Services;

public class CryptoService
{
    // レガシー（Windows版互換・個別フィールド暗号化）定数
    private const int LegacySaltSize = 16;
    private const int LegacyIvSize = 16;
    private const int LegacyIterations = 100000;

    // Vault v1（ファイル全体暗号化・AES-256-GCM + PBKDF2-SHA256 600,000回）定数
    private static readonly byte[] VaultMagic = "PMV1"u8.ToArray();
    private const uint VaultVersion = 1;
    private const uint DefaultVaultIterations = 600000;
    private const uint MinVaultIterations = 100000;
    private const uint MaxVaultIterations = 10000000;
    private const int KeySize = 32;
    private const int VaultSaltSize = 16;
    private const int VaultNonceSize = 12;
    private const int VaultTagSize = 16;
    private const int VaultAadSize = 4 + 4 + 4; // Magic(4) + Version(4) + Iterations(4)
    private const int VaultHeaderSize = VaultAadSize + VaultSaltSize + VaultNonceSize + VaultTagSize;

    /// <summary>
    /// ファイル全体のバイト列を AES-256-GCM + PBKDF2-SHA256 (600,000回) で暗号化する。
    /// フォーマット: [Magic "PMV1" (4B)] [Version (4B LE)] [Iterations (4B LE)] [Salt (16B)] [Nonce (12B)] [Tag (16B)] [Ciphertext]
    /// ヘッダー先頭12B（Magic+Version+Iterations）を AAD として認証対象に含める。
    /// </summary>
    public byte[] EncryptVault(byte[] plainBytes, string passphrase)
    {
        var salt = new byte[VaultSaltSize];
        var nonce = new byte[VaultNonceSize];
        RandomNumberGenerator.Fill(salt);
        RandomNumberGenerator.Fill(nonce);

        var output = new byte[VaultHeaderSize + plainBytes.Length];
        var headerAad = output.AsSpan(0, VaultAadSize);

        VaultMagic.CopyTo(headerAad[..4]);
        BinaryPrimitives.WriteUInt32LittleEndian(headerAad.Slice(4, 4), VaultVersion);
        BinaryPrimitives.WriteUInt32LittleEndian(headerAad.Slice(8, 4), DefaultVaultIterations);

        salt.CopyTo(output.AsSpan(VaultAadSize, VaultSaltSize));
        nonce.CopyTo(output.AsSpan(VaultAadSize + VaultSaltSize, VaultNonceSize));

        var tagSpan = output.AsSpan(VaultAadSize + VaultSaltSize + VaultNonceSize, VaultTagSize);
        var cipherSpan = output.AsSpan(VaultHeaderSize, plainBytes.Length);

        var key = Rfc2898DeriveBytes.Pbkdf2(
            passphrase,
            salt,
            (int)DefaultVaultIterations,
            HashAlgorithmName.SHA256,
            KeySize);

        try
        {
            using var aesGcm = new AesGcm(key, VaultTagSize);
            aesGcm.Encrypt(nonce, plainBytes, cipherSpan, tagSpan, headerAad);
            return output;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>
    /// Vault v1 形式の暗号化バイト列を AES-256-GCM で復号・認証する。
    /// 改ざんやパスフレーズ誤りがある場合は CryptographicException をスローする。
    /// </summary>
    public byte[] DecryptVault(byte[] vaultBytes, string passphrase)
    {
        if (vaultBytes.Length < VaultHeaderSize)
            throw new CryptographicException("暗号ファイルのサイズが不正です。");

        var headerAad = vaultBytes.AsSpan(0, VaultAadSize);
        if (!headerAad[..4].SequenceEqual(VaultMagic))
            throw new CryptographicException("未知の暗号ファイル形式です。");

        var version = BinaryPrimitives.ReadUInt32LittleEndian(headerAad.Slice(4, 4));
        if (version != VaultVersion)
            throw new CryptographicException($"未対応の暗号ファイルバージョンです: {version}");

        var iterations = BinaryPrimitives.ReadUInt32LittleEndian(headerAad.Slice(8, 4));
        if (iterations < MinVaultIterations || iterations > MaxVaultIterations)
            throw new CryptographicException("鍵導出パラメータが不正です。");

        var salt = vaultBytes.AsSpan(VaultAadSize, VaultSaltSize);
        var nonce = vaultBytes.AsSpan(VaultAadSize + VaultSaltSize, VaultNonceSize);
        var tag = vaultBytes.AsSpan(VaultAadSize + VaultSaltSize + VaultNonceSize, VaultTagSize);
        var cipherText = vaultBytes.AsSpan(VaultHeaderSize);

        var plainBytes = new byte[cipherText.Length];
        var key = Rfc2898DeriveBytes.Pbkdf2(
            passphrase,
            salt,
            (int)iterations,
            HashAlgorithmName.SHA256,
            KeySize);

        try
        {
            using var aesGcm = new AesGcm(key, VaultTagSize);
            aesGcm.Decrypt(nonce, cipherText, tag, plainBytes, headerAad);
            return plainBytes;
        }
        catch
        {
            CryptographicOperations.ZeroMemory(plainBytes);
            throw;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>
    /// レガシー CSV（Windows 版互換）の個別フィールド暗号化（AES-256-CBC + PBKDF2-SHA256 100,000回）。
    /// </summary>
    public string Encrypt(string plainText, string passphrase)
    {
        var salt = new byte[LegacySaltSize];
        var iv = new byte[LegacyIvSize];
        RandomNumberGenerator.Fill(salt);
        RandomNumberGenerator.Fill(iv);

        var key = DeriveLegacyKey(passphrase, salt);
        try
        {
            byte[] cipherText;
            using (var aes = Aes.Create())
            {
                aes.Key = key;
                aes.IV = iv;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;

                using var encryptor = aes.CreateEncryptor();
                var plainBytes = Encoding.UTF8.GetBytes(plainText);
                try
                {
                    cipherText = encryptor.TransformFinalBlock(plainBytes, 0, plainBytes.Length);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(plainBytes);
                }
            }

            var result = new byte[LegacySaltSize + LegacyIvSize + cipherText.Length];
            Buffer.BlockCopy(salt, 0, result, 0, LegacySaltSize);
            Buffer.BlockCopy(iv, 0, result, LegacySaltSize, LegacyIvSize);
            Buffer.BlockCopy(cipherText, 0, result, LegacySaltSize + LegacyIvSize, cipherText.Length);

            return Convert.ToBase64String(result);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>
    /// レガシー CSV（Windows 版互換）の個別フィールド復号（AES-256-CBC + PBKDF2-SHA256 100,000回）。
    /// </summary>
    public string Decrypt(string base64, string passphrase)
    {
        var data = Convert.FromBase64String(base64);
        if (data.Length < LegacySaltSize + LegacyIvSize)
            throw new CryptographicException("暗号データの形式が不正です。");

        var salt = new byte[LegacySaltSize];
        var iv = new byte[LegacyIvSize];
        var cipherText = new byte[data.Length - LegacySaltSize - LegacyIvSize];

        Buffer.BlockCopy(data, 0, salt, 0, LegacySaltSize);
        Buffer.BlockCopy(data, LegacySaltSize, iv, 0, LegacyIvSize);
        Buffer.BlockCopy(data, LegacySaltSize + LegacyIvSize, cipherText, 0, cipherText.Length);

        var key = DeriveLegacyKey(passphrase, salt);
        try
        {
            using var aes = Aes.Create();
            aes.Key = key;
            aes.IV = iv;
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;

            using var decryptor = aes.CreateDecryptor();
            var plainBytes = decryptor.TransformFinalBlock(cipherText, 0, cipherText.Length);
            try
            {
                return Encoding.UTF8.GetString(plainBytes);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plainBytes);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private static byte[] DeriveLegacyKey(string passphrase, byte[] salt)
    {
        return Rfc2898DeriveBytes.Pbkdf2(
            passphrase,
            salt,
            LegacyIterations,
            HashAlgorithmName.SHA256,
            KeySize);
    }
}
