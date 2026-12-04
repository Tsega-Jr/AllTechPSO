namespace AllTech.Payments.Implementation.Services.Encryption;

/// <summary>
/// Encrypts and decrypts provider credential secrets stored in the database.
/// Uses AES-256-GCM so that the ciphertext is tamper-evident.
/// The encryption key is read from appsettings: Encryption:CredentialKey (base64, 32 bytes).
/// </summary>
public interface ICredentialEncryptionService
{
    /// <summary>Encrypts plaintext. Returns a base64-encoded string (nonce + ciphertext + tag).</summary>
    string Encrypt(string plaintext);

    /// <summary>Decrypts a base64-encoded ciphertext previously produced by <see cref="Encrypt"/>.</summary>
    string Decrypt(string ciphertext);
}
