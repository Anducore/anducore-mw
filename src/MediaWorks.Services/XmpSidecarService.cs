using System.Security;
using System.Text;
using MediaWorks.Core.Entities;
using MediaWorks.Core.Storage;

namespace MediaWorks.Services;

/// <summary>
/// Escreve sidecars .xmp (rating, color label, keywords, anotação) ao lado
/// do arquivo — interoperável com Lightroom/digiKam/etc. Não destrutivo.
/// </summary>
public static class XmpSidecarService
{
    /// <summary>Monta o pacote XMP padrão para um arquivo.</summary>
    public static string BuildPacket(FileItem file, string? annotation)
    {
        var sb = new StringBuilder();
        sb.Append("""
            <?xpacket begin="﻿" id="W5M0MpCehiHzreSzNTczkc9d"?>
            <x:xmpmeta xmlns:x="adobe:ns:meta/">
             <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
              <rdf:Description rdf:about=""
                xmlns:xmp="http://ns.adobe.com/xap/1.0/"
                xmlns:dc="http://purl.org/dc/elements/1.1/">
            """);

        if (file.Rating > 0)
            sb.Append($"\n   <xmp:Rating>{file.Rating}</xmp:Rating>");
        if (!string.IsNullOrEmpty(file.ColorLabel) && file.ColorLabel != "none")
            sb.Append($"\n   <xmp:Label>{XmlEsc(
                char.ToUpperInvariant(file.ColorLabel[0]) + file.ColorLabel[1..])}</xmp:Label>");

        var keywords = file.FileKeywords.Select(fk => fk.Keyword.Name).ToList();
        if (keywords.Count > 0)
        {
            sb.Append("\n   <dc:subject><rdf:Bag>");
            foreach (var kw in keywords)
                sb.Append($"\n    <rdf:li>{XmlEsc(kw)}</rdf:li>");
            sb.Append("\n   </rdf:Bag></dc:subject>");
        }

        if (!string.IsNullOrWhiteSpace(annotation))
            sb.Append($"""

               <dc:description><rdf:Alt>
                <rdf:li xml:lang="x-default">{XmlEsc(annotation)}</rdf:li>
               </rdf:Alt></dc:description>
            """);

        sb.Append("""

              </rdf:Description>
             </rdf:RDF>
            </x:xmpmeta>
            <?xpacket end="w"?>
            """);
        return sb.ToString();
    }

    private static string XmlEsc(string? v)
        => v is null ? "" : SecurityElement.Escape(v) ?? "";

    /// <summary>Escreve {arquivo}.xmp junto ao original (apenas volumes locais).</summary>
    public static async Task<bool> WriteAsync(IStorageProvider storage, FileItem file,
        string? annotation, CancellationToken ct = default)
    {
        if (file.Folder.Volume.Kind != VolumeKind.Local) return false;
        var xmpPath = FileOpsService.AbsolutePath(file) + ".xmp";
        var bytes = Encoding.UTF8.GetBytes(BuildPacket(file, annotation));
        await using var s = await storage.OpenWriteAsync(xmpPath, ct);
        await s.WriteAsync(bytes, ct);
        return true;
    }
}
