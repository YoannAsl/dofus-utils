using System.Security.Cryptography;
using System.Text;

namespace AtelierDofus.Core.Text;

public static class TextHash
{
    public static string Of(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
