using System.Buffers.Binary;
using System.Security.Cryptography;
using Microsoft.AspNetCore.WebUtilities;

namespace Tajamar.Web.Notificaciones;

internal static class CifradoPush
{
    private const int LongitudClavePublica = 65;
    private const int LongitudAutenticacion = 16;
    private const int TamanoRegistro = 4096;
    private const int LongitudEtiqueta = 16;

    internal static string? ValidarMaterial(string? clavePublica, string? autenticacion)
    {
        if (clavePublica is not { Length: 87 } || autenticacion is not { Length: 22 })
        {
            return null;
        }

        try
        {
            var punto = WebEncoders.Base64UrlDecode(clavePublica);
            var secreto = WebEncoders.Base64UrlDecode(autenticacion);
            if (punto.Length != LongitudClavePublica || punto[0] != 4 || secreto.Length != LongitudAutenticacion)
            {
                return null;
            }

            using var receptor = AbrirClavePublica(punto);
            return $"{WebEncoders.Base64UrlEncode(punto)}.{WebEncoders.Base64UrlEncode(secreto)}";
        }
        catch (Exception error) when (error is FormatException or CryptographicException)
        {
            return null;
        }
    }

    internal static byte[] Cifrar(string material, byte[] mensaje)
    {
        // RFC 8291 y RFC 8188: un único registro, con la clave pública efímera en la cabecera.
        const int longitudSal = 16;
        const int longitudCabecera = longitudSal + sizeof(int) + 1 + LongitudClavePublica;
        if (mensaje.Length + longitudCabecera + 1 + LongitudEtiqueta > TamanoRegistro)
        {
            throw new ArgumentOutOfRangeException(nameof(mensaje));
        }

        var partes = material.Split('.', 2);
        var claveReceptor = WebEncoders.Base64UrlDecode(partes[0]);
        var autenticacion = WebEncoders.Base64UrlDecode(partes[1]);
        using var emisor = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        using var receptor = AbrirClavePublica(claveReceptor);
        var puntoEmisor = emisor.ExportParameters(false).Q;
        byte[] claveEmisor = [4, .. puntoEmisor.X!, .. puntoEmisor.Y!];
        byte[] contexto = [.. "WebPush: info\0"u8, .. claveReceptor, .. claveEmisor];

        using var publicaReceptor = receptor.PublicKey;
        var secretoCompartido = emisor.DeriveRawSecretAgreement(publicaReceptor);
        var ikm = HKDF.DeriveKey(HashAlgorithmName.SHA256, secretoCompartido, 32, autenticacion, contexto);
        var sal = RandomNumberGenerator.GetBytes(longitudSal);
        var clave = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 16, sal, "Content-Encoding: aes128gcm\0"u8.ToArray());
        var nonce = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 12, sal, "Content-Encoding: nonce\0"u8.ToArray());

        byte[] registro = [.. mensaje, 2];
        var salida = new byte[longitudCabecera + registro.Length + LongitudEtiqueta];
        sal.CopyTo(salida, 0);
        BinaryPrimitives.WriteInt32BigEndian(salida.AsSpan(longitudSal), TamanoRegistro);
        salida[longitudSal + sizeof(int)] = LongitudClavePublica;
        claveEmisor.CopyTo(salida, longitudSal + sizeof(int) + 1);

        using var cifrado = new AesGcm(clave, LongitudEtiqueta);
        cifrado.Encrypt(nonce, registro, salida.AsSpan(longitudCabecera, registro.Length),
            salida.AsSpan(longitudCabecera + registro.Length, LongitudEtiqueta));
        return salida;
    }

    private static ECDiffieHellman AbrirClavePublica(byte[] punto) =>
        ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = punto[1..33], Y = punto[33..] }
        });
}
