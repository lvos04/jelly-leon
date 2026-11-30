using System;
using System.IO;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.JellyLeon.Modules.Devices;

/// <summary>
/// De enige schrijfactie van F5 buiten de eigen opslag (BOUWPLAN F5.4.2): <c>encoding.xml</c> via de officiële route van de
/// server (<c>SaveConfiguration("encoding", …)</c>). Alleen <see cref="GpuAssistent"/> roept dit aan, na voorstel met
/// <c>preview_hash</c>, D08-bevestiging, de controle op lopende transcodes en een back-up. De analyzer staat
/// <c>SaveConfiguration</c> alleen in deze klasse toe; ook het lezen van het pad en het omzetten van de XML gebeurt hier.
/// </summary>
internal sealed class EncodingAssistantApplier
{
    public const string Sleutel = "encoding";

    private readonly IConfigurationManager _configuratie;
    private readonly IXmlSerializer _xml;
    private readonly IApplicationPaths _paden;

    public EncodingAssistantApplier(IConfigurationManager configuratie, IXmlSerializer xml, IApplicationPaths paden)
    {
        _configuratie = configuratie;
        _xml = xml;
        _paden = paden;
    }

    /// <summary>Gets het pad van <c>encoding.xml</c> zoals de server het zelf opbouwt (configuratiemap + sleutel + .xml).</summary>
    public string Pad => Path.Combine(_paden.ConfigurationDirectoryPath, Sleutel + ".xml");

    /// <summary>De bytes van het bestand zoals de server het schreef; null als het (nog) niet bestaat.</summary>
    public byte[]? Lees() => File.Exists(Pad) ? File.ReadAllBytes(Pad) : null;

    /// <summary>Zet de XML om naar <see cref="EncodingOptions"/> (de deserialisatie van de server) en slaat die op.</summary>
    public void Schrijf(byte[] xml)
    {
        var opties = _xml.DeserializeFromBytes(typeof(EncodingOptions), xml) as EncodingOptions
            ?? throw new InvalidOperationException("encoding.xml is niet om te zetten.");
        _configuratie.SaveConfiguration(Sleutel, opties);
    }
}
