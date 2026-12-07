using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace TADSS.Policy.Routing;

/// <summary>
/// Ô của một đơn vị trong thí nghiệm (K8): <c>HMAC-SHA256(secret, UTF8(id + "|" + salt + "|" + unitKey))</c>, 8 byte đầu đọc
/// big-endian thành <see cref="ulong"/>, lấy dư cho <see cref="BucketCount"/>. Bí mật ngăn người ngoài đoán trước nhánh của một khách.
/// </summary>
public static class ExperimentBucketer
{
    /// <summary>Số ô (0…9999).</summary>
    public const int BucketCount = 10_000;

    /// <summary>Phiên bản phép băm được hỗ trợ.</summary>
    public const string HashVersion = "HMAC-SHA256-v1";

    /// <summary>Ô của một đơn vị.</summary>
    /// <param name="secret">Bí mật của thí nghiệm (không rỗng).</param>
    /// <param name="experimentId">Mã thí nghiệm.</param>
    /// <param name="salt">Muối.</param>
    /// <param name="unitKey">Khóa đơn vị (mã khách hoặc mã đơn).</param>
    public static int Bucket(byte[] secret, string experimentId, string salt, string unitKey)
    {
        ArgumentNullException.ThrowIfNull(secret);
        ArgumentNullException.ThrowIfNull(experimentId);
        ArgumentNullException.ThrowIfNull(salt);
        ArgumentNullException.ThrowIfNull(unitKey);
        if (secret.Length == 0)
        {
            throw new ArgumentException("Bí mật của thí nghiệm không được rỗng.", nameof(secret));
        }

        var hash = HMACSHA256.HashData(secret, Encoding.UTF8.GetBytes($"{experimentId}|{salt}|{unitKey}"));
        return (int)(BinaryPrimitives.ReadUInt64BigEndian(hash) % BucketCount);
    }
}
