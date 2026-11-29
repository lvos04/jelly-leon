using System;
using System.Collections.Generic;

namespace Jellyfin.Plugin.JellyLeon.Modules.Segments.Audio;

/// <summary>
/// Leest de gecomprimeerde chromaprint-vingerafdruk (<c>-f chromaprint -fp_format base64</c>) uit de featurecache terug
/// naar de ruwe 32-bitswaarden, zoals <c>chromaprint_decode_fingerprint</c>: kop (algoritme, 24-bits aantal), XOR-delta's
/// als bitposities in 3-bitswaarden, uitzonderingen boven 6 in 5-bitswaarden.
/// </summary>
internal static class Chromaprint
{
    /// <summary>Tijd tussen twee waarden: frame van 4096 samples met 2/3 overlap op 11025 Hz.</summary>
    public const double Stap = 4096.0 / 3 / 11025;

    /// <summary>Een waarde vat 16 chromaframes (breedste classifier) plus 5 filtertaps samen: zoveel waarden reikt hij verder.</summary>
    public const int Venster = 19;

    /// <summary>Hooguit zoveel waarden (ruim 8 uur audio): een groter aantal is een beschadigde invoer.</summary>
    public const int MaxWaarden = 250_000;

    /// <summary>De ruwe waarden; een lege lijst bij een lege, beschadigde of te grote invoer (de cache is weggooibaar).</summary>
    public static uint[] Decodeer(string? tekst)
    {
        if (string.IsNullOrWhiteSpace(tekst))
        {
            return [];
        }

        byte[] data;
        try
        {
            var b64 = tekst.Trim().Replace('-', '+').Replace('_', '/');
            data = Convert.FromBase64String(b64.PadRight(b64.Length + ((4 - (b64.Length % 4)) % 4), '='));
        }
        catch (FormatException)
        {
            return [];
        }

        if (data.Length < 4)
        {
            return [];
        }

        var aantal = (data[1] << 16) | (data[2] << 8) | data[3];
        if (aantal is 0 or > MaxWaarden)
        {
            return [];
        }

        // Normale bits tot het aantal afsluitende nullen gelijk is aan het aantal waarden.
        var normaal = new List<int>();
        var gevonden = 0;
        var uitzonderingen = 0;
        foreach (var waarde in Bits(data, 4, 3))
        {
            normaal.Add(waarde);
            if (waarde == 0 && ++gevonden == aantal)
            {
                break;
            }

            if (waarde == 7)
            {
                uitzonderingen++;
            }
        }

        if (gevonden != aantal)
        {
            return [];
        }

        var extra = new List<int>(uitzonderingen);
        foreach (var waarde in Bits(data, 4 + (((normaal.Count * 3) + 7) / 8), 5))
        {
            if (extra.Count == uitzonderingen)
            {
                break;
            }

            extra.Add(waarde);
        }

        if (extra.Count != uitzonderingen)
        {
            return [];
        }

        var uit = new uint[aantal];
        var j = 0;
        var i = 0;
        var laatste = 0;
        uint deel = 0;
        foreach (var ruw in normaal)
        {
            var bit = ruw == 7 ? 7 + extra[j++] : ruw;
            if (bit == 0)
            {
                uit[i] = i > 0 ? deel ^ uit[i - 1] : deel;
                i++;
                deel = 0;
                laatste = 0;
                continue;
            }

            bit += laatste;
            laatste = bit;
            if (bit > 32)
            {
                return [];
            }

            deel |= 1u << (bit - 1);
        }

        return uit;
    }

    private static IEnumerable<int> Bits(byte[] data, int begin, int breedte)
    {
        var buffer = 0;
        var aantal = 0;
        for (var p = begin; p < data.Length; p++)
        {
            buffer |= data[p] << aantal;
            aantal += 8;
            while (aantal >= breedte)
            {
                yield return buffer & ((1 << breedte) - 1);
                buffer >>= breedte;
                aantal -= breedte;
            }
        }
    }
}
