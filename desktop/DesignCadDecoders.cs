// ============================================================================
// NillyView Pro — Native Universal Design, Print, Affinity, Corel, CAD & 3D Decoders
// created by Nilly graphics (Sotiris Christos) — https://nillygraphics.com/
// Strictly C# 5 compatible (.NET Framework 4.x csc.exe — 0 external DLLs!)
// Decodes: AI/AIT/PDF (WinRT Direct2D), EPS/PS, PSD/PSB (8/16-bit + CMYK),
// InDesign (INDD/INDT/IDML), ALL Affinity (.af/.afdesign/.afphoto/.afpub/...),
// CorelDRAW (CDR/CDT/CMX/CPT/DES), AutoCAD (DWG/DWT/DXF/DWFx), Fusion 360 (F3D/F3Z),
// Architecture/BIM (RVT/RFA/SKP/3DM/PLN/IFC/DGN), Mechanical CAD (STEP/IGES/SLDPRT/IPT),
// 3D Meshes (STL/OBJ/3MF/PLY/GLB/BLEND), WMF/EMF, Krita/Sketch/XD/Figma & Radiance HDR!
// ============================================================================

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NillyViewPro
{
    internal static class DesignCadDecoders
    {
        private static readonly byte[] PngSig = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        private static readonly byte[] DwgThumbSentinel = new byte[]
        {
            0x1F, 0x25, 0x6D, 0x07, 0xD4, 0x36, 0x28, 0x28,
            0x9D, 0x57, 0xCA, 0x3F, 0x9D, 0x44, 0x10, 0x2B
        };

        // Main entry point for all Graphic Design, Prepress, Architecture, CAD & 3D formats
        public static byte[] TryDecodeDesignOrCad(string filePath, string ext, int maxDim, out string mime, out string tier, out string metaNote)
        {
            byte[] res = TryDecodeDesignOrCadCore(filePath, ext, maxDim, out mime, out tier, out metaNote);
            // Smoothly anti-alias small embedded raster previews inside vector formats (e.g. CorelDRAW 256px BMP) so zooming never shows blocky pixels!
            if (res != null && res.Length > 0 && maxDim >= 1000 && mime != "image/svg+xml" && IsVectorPreviewExt(ext))
            {
                byte[] smoothed = SmoothTinyVectorPreviewToPng(res, 1400);
                if (smoothed != null) { res = smoothed; mime = "image/png"; }
            }
            return res;
        }

        private static bool IsVectorPreviewExt(string ext)
        {
            return ext == ".cdr" || ext == ".cdt" || ext == ".cmx" || ext == ".ccx" || ext == ".des" ||
                   ext == ".ai" || ext == ".ait" || ext == ".eps" || ext == ".epsf" || ext == ".epsi" ||
                   ext == ".afdesign" || ext == ".afpub" || ext == ".af" || ext == ".indd" || ext == ".indt" || ext == ".idml" ||
                   ext == ".dwg" || ext == ".dwt";
        }

        private static byte[] SmoothTinyVectorPreviewToPng(byte[] raw, int minTargetEdge)
        {
            try
            {
                using (MemoryStream ms = new MemoryStream(raw))
                using (Image src = Image.FromStream(ms, false, true))
                {
                    int w = src.Width, h = src.Height;
                    int maxSide = Math.Max(w, h);
                    if (maxSide <= 0 || maxSide >= 900) return null; // Already high-res!
                    double sc = (double)minTargetEdge / maxSide;
                    int nw = Math.Max(64, (int)Math.Round(w * sc));
                    int nh = Math.Max(64, (int)Math.Round(h * sc));
                    using (Bitmap dst = new Bitmap(nw, nh, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                    using (Graphics g = Graphics.FromImage(dst))
                    using (ImageAttributes ia = new ImageAttributes())
                    {
                        ia.SetWrapMode(WrapMode.TileFlipXY);
                        g.CompositingMode = CompositingMode.SourceCopy;
                        g.CompositingQuality = CompositingQuality.HighQuality;
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.SmoothingMode = SmoothingMode.HighQuality;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawImage(src, new Rectangle(0, 0, nw, nh), 0, 0, w, h, GraphicsUnit.Pixel, ia);
                        using (MemoryStream outMs = new MemoryStream())
                        {
                            dst.Save(outMs, ImageFormat.Png);
                            return outMs.ToArray();
                        }
                    }
                }
            }
            catch { return null; }
        }

        private static byte[] TryDecodeDesignOrCadCore(string filePath, string ext, int maxDim, out string mime, out string tier, out string metaNote)
        {
            mime = "image/png";
            tier = "";
            metaNote = "";
            if (string.IsNullOrEmpty(ext)) return null;

            try
            {
                // 1. Adobe Illustrator (.ai / .ait) & PDF (.pdf)
                if (ext == ".ai" || ext == ".ait" || ext == ".pdf")
                {
                    if (HasPdfHeader(filePath))
                    {
                        byte[] pdfPng = TryDecodeWinRtPdf(filePath, maxDim, out metaNote);
                        if (pdfPng != null && pdfPng.Length > 0)
                        {
                            tier = ext == ".pdf" ? "PDF-Vector" : "AI-Vector";
                            mime = "image/png";
                            return pdfPng;
                        }
                    }
                    byte[] xmpImg = TryExtractXmpThumbnail(filePath, out mime);
                    if (xmpImg != null && xmpImg.Length > 0)
                    {
                        tier = "Adobe-XMP";
                        metaNote = ext == ".pdf" ? "PDF XMP Preview" : "Adobe Illustrator Preview";
                        return xmpImg;
                    }
                    if (ext == ".ai" || ext == ".ait")
                    {
                        byte[] psPng = TryRenderPostScriptVector(filePath, maxDim, out metaNote);
                        if (psPng != null && psPng.Length > 0) { tier = "AI-PostScript"; mime = "image/png"; return psPng; }
                    }
                    return null;
                }

                // 2. EPS / PostScript (.eps / .epsf / .epsi / .ps)
                if (ext == ".eps" || ext == ".epsf" || ext == ".epsi" || ext == ".ps")
                {
                    byte[] epsBytes = TryDecodeEps(filePath, maxDim, out mime, out tier, out metaNote);
                    if (epsBytes != null && epsBytes.Length > 0) return epsBytes;
                    return null;
                }

                // 3. Adobe Photoshop ALL formats (.psd / .psb / .pdd / .psdt)
                if (ext == ".psd" || ext == ".psb" || ext == ".pdd" || ext == ".psdt")
                {
                    byte[] psdBytes = TryDecodePsdOrPsb(filePath, out mime, out metaNote);
                    if (psdBytes != null && psdBytes.Length > 0)
                    {
                        tier = ext == ".psb" ? "PSB-Native" : "PSD-Native";
                        return psdBytes;
                    }
                    byte[] xmpImg = TryExtractXmpThumbnail(filePath, out mime);
                    if (xmpImg != null && xmpImg.Length > 0) { tier = "PSD-XMP"; return xmpImg; }
                    return null;
                }

                // 4. Adobe InDesign (.indd / .indt / .indl / .indb / .inx / .idml)
                if (ext == ".indd" || ext == ".indt" || ext == ".indl" || ext == ".indb" || ext == ".inx")
                {
                    byte[] xmpImg = TryExtractXmpThumbnail(filePath, out mime);
                    if (xmpImg != null && xmpImg.Length > 0)
                    {
                        tier = "InDesign-XMP";
                        metaNote = "Adobe InDesign Preview";
                        return xmpImg;
                    }
                    byte[] emb = TryExtractEmbeddedRaster(filePath, out mime);
                    if (emb != null && emb.Length > 0) { tier = "InDesign-Embedded"; metaNote = "Adobe InDesign"; return emb; }
                    return null;
                }
                if (ext == ".idml")
                {
                    byte[] z = TryDecodeZipContainerPreview(filePath, ext, maxDim, out mime, out metaNote);
                    if (z != null && z.Length > 0) { tier = "IDML-Package"; return z; }
                    return null;
                }

                // 5. ALL Affinity formats (.afdesign, .afphoto, .afpub, .af, .aftemplate, .afpackage, .afassets, .afbrushes, .afstyles)
                if (ext == ".afdesign" || ext == ".afphoto" || ext == ".afpub" || ext == ".af" ||
                    ext == ".aftemplate" || ext == ".afpackage" || ext == ".afassets" || ext == ".afbrushes" || ext == ".afstyles")
                {
                    byte[] afPng = TryExtractEmbeddedPng(filePath);
                    if (afPng != null && afPng.Length > 0)
                    {
                        tier = "Affinity-Native";
                        mime = "image/png";
                        metaNote = DescribeAffinity(ext);
                        return afPng;
                    }
                    byte[] afEmb = TryExtractEmbeddedRaster(filePath, out mime);
                    if (afEmb != null && afEmb.Length > 0) { tier = "Affinity-Preview"; metaNote = DescribeAffinity(ext); return afEmb; }
                    return null;
                }

                // 6. ALL CorelDRAW & Corel Graphics (.cdr, .cdt, .cmx, .cpt, .ccx, .des, .pat)
                if (ext == ".cdr" || ext == ".cdt" || ext == ".des" || ext == ".cmx" || ext == ".ccx" || ext == ".cpt" || ext == ".pat")
                {
                    if (IsZipFile(filePath))
                    {
                        byte[] z = TryDecodeZipContainerPreview(filePath, ext, maxDim, out mime, out metaNote);
                        if (z != null && z.Length > 0) { tier = "Corel-ZIP"; return z; }
                    }
                    byte[] riff = TryDecodeCorelRiff(filePath, out mime, out metaNote);
                    if (riff != null && riff.Length > 0) { tier = "Corel-RIFF"; return riff; }
                    byte[] emb = TryExtractEmbeddedRaster(filePath, out mime);
                    if (emb != null && emb.Length > 0) { tier = "Corel-Embedded"; metaNote = "Corel Graphics"; return emb; }
                    return null;
                }

                // 7. AutoCAD DWG / DWT (.dwg / .dwt)
                if (ext == ".dwg" || ext == ".dwt")
                {
                    byte[] dwg = TryDecodeDwg(filePath, maxDim, out mime, out metaNote);
                    if (dwg != null && dwg.Length > 0) { tier = "AutoCAD-DWG"; return dwg; }
                    byte[] emb = TryExtractEmbeddedRaster(filePath, out mime);
                    if (emb != null && emb.Length > 0) { tier = "AutoCAD-Embedded"; return emb; }
                    return null;
                }

                // 8. AutoCAD DXF (.dxf) — Real 2D Vector CAD Renderer (True Infinite-Zoom SVG for Full View!)
                if (ext == ".dxf")
                {
                    byte[] dxf = TryDecodeDxf(filePath, maxDim, out mime, out metaNote);
                    if (dxf != null && dxf.Length > 0) { tier = "AutoCAD-DXF"; return dxf; }
                    return null;
                }

                // 9. Autodesk Fusion 360 (.f3d, .f3z), AutoCAD DWFx (.dwfx, .dwf), 3MF (.3mf) & ZIP Design Docs (.kra, .ora, .sketch, .xd, .fig, .procreate)
                if (ext == ".f3d" || ext == ".f3z" || ext == ".dwfx" || ext == ".dwf" || ext == ".3mf" ||
                    ext == ".kra" || ext == ".ora" || ext == ".sketch" || ext == ".xd" || ext == ".fig" || ext == ".procreate")
                {
                    if (IsZipFile(filePath))
                    {
                        byte[] z = TryDecodeZipContainerPreview(filePath, ext, maxDim, out mime, out metaNote);
                        if (z != null && z.Length > 0)
                        {
                            tier = (ext == ".f3d" || ext == ".f3z") ? "Fusion360-Native" : (ext.TrimStart('.').ToUpperInvariant() + "-Package");
                            return z;
                        }
                    }
                    byte[] emb = TryExtractEmbeddedRaster(filePath, out mime);
                    if (emb != null && emb.Length > 0) { tier = "Design-Preview"; return emb; }
                    return null;
                }

                // 10. 3D CAD Meshes (.stl, .obj, .ply) — Real Pure-C# 3D Isometric Shaded Renderer!
                if (ext == ".stl" || ext == ".obj" || ext == ".ply")
                {
                    byte[] m3d = TryDecode3DMesh(filePath, ext, maxDim, out metaNote);
                    if (m3d != null && m3d.Length > 0) { tier = "3D-CAD-Render"; mime = "image/png"; return m3d; }
                    return null;
                }

                // 11. Mechanical / Architecture B-Rep & BIM (.step, .stp, .iges, .igs, .ifc)
                if (ext == ".step" || ext == ".stp" || ext == ".iges" || ext == ".igs" || ext == ".ifc")
                {
                    byte[] cad3d = TryDecodeStepIgesIfc(filePath, ext, maxDim, out metaNote);
                    if (cad3d != null && cad3d.Length > 0) { tier = ext.TrimStart('.').ToUpperInvariant() + "-CAD"; mime = "image/png"; return cad3d; }
                    return null;
                }

                // 12. Architecture / BIM / Mechanical / 3D Proprietary Containers (Revit, SketchUp, Rhino, SolidWorks, Inventor, ArchiCAD, 3ds Max, C4D, DGN, GLB, XCF, CLIP, ABR)
                if (ext == ".rvt" || ext == ".rfa" || ext == ".rte" || ext == ".skp" || ext == ".3dm" ||
                    ext == ".pln" || ext == ".pla" || ext == ".gsm" || ext == ".dgn" ||
                    ext == ".sldprt" || ext == ".sldasm" || ext == ".slddrw" ||
                    ext == ".ipt" || ext == ".iam" || ext == ".idw" ||
                    ext == ".max" || ext == ".c4d" || ext == ".glb" || ext == ".fbx" ||
                    ext == ".xcf" || ext == ".clip" || ext == ".abr")
                {
                    byte[] emb = TryExtractEmbeddedRaster(filePath, out mime);
                    if (emb != null && emb.Length > 0)
                    {
                        tier = ext.TrimStart('.').ToUpperInvariant() + "-Preview";
                        metaNote = DescribeCadOrDesign(ext);
                        return emb;
                    }
                    return null;
                }

                // 13. Blender (.blend)
                if (ext == ".blend")
                {
                    byte[] bl = TryDecodeBlendThumbnail(filePath, out metaNote);
                    if (bl != null && bl.Length > 0) { tier = "Blender-Native"; mime = "image/png"; return bl; }
                    return null;
                }

                // 14. Windows Vector Metafiles (.wmf, .emf)
                if (ext == ".wmf" || ext == ".emf")
                {
                    byte[] mf = TryDecodeMetafile(filePath, maxDim);
                    if (mf != null && mf.Length > 0) { tier = "Metafile-Vector"; mime = "image/png"; metaNote = ext.TrimStart('.').ToUpperInvariant() + " Vector"; return mf; }
                    return null;
                }

                // 15. Radiance HDR (.hdr)
                if (ext == ".hdr")
                {
                    byte[] hdr = TryDecodeRadianceHdr(filePath, out metaNote);
                    if (hdr != null && hdr.Length > 0) { tier = "HDR-ToneMap"; mime = "image/png"; return hdr; }
                    return null;
                }
            }
            catch { }
            return null;
        }

        public static string ExtractDesignMetadataNote(string filePath, string ext)
        {
            try
            {
                if (ext == ".dwg" || ext == ".dwt")
                {
                    using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    {
                        byte[] b = new byte[6];
                        if (fs.Read(b, 0, 6) == 6) return DescribeDwgVersion(Encoding.ASCII.GetString(b));
                    }
                }
                if (ext == ".ai" || ext == ".ait") return HasPdfHeader(filePath) ? "Adobe Illustrator (PDF Vector)" : "Adobe Illustrator (PostScript)";
                if (ext == ".eps" || ext == ".epsf" || ext == ".epsi") return "Encapsulated PostScript (EPS)";
                if (ext == ".ps") return "PostScript Vector";
                if (ext == ".psd") return "Adobe Photoshop Document";
                if (ext == ".psb") return "Adobe Photoshop Big (PSB)";
                if (ext == ".indd" || ext == ".indt" || ext == ".idml") return "Adobe InDesign";
                if (ext.StartsWith(".af")) return DescribeAffinity(ext);
                if (ext == ".cdr" || ext == ".cdt" || ext == ".cmx" || ext == ".cpt" || ext == ".des") return "CorelDRAW / Corel Suite";
                if (ext == ".f3d" || ext == ".f3z") return "Autodesk Fusion 360";
                if (ext == ".dxf") return "AutoCAD DXF Vector";
                if (ext == ".stl") return "3D STL Mesh";
                if (ext == ".obj") return "Wavefront 3D OBJ";
                if (ext == ".3mf") return "3D Manufacturing (3MF)";
                if (ext == ".step" || ext == ".stp") return "STEP 3D CAD (ISO 10303)";
                if (ext == ".iges" || ext == ".igs") return "IGES 3D CAD";
                if (ext == ".ifc") return "IFC BIM Architecture";
                return DescribeCadOrDesign(ext);
            }
            catch { return ""; }
        }

        private static string DescribeAffinity(string ext)
        {
            if (ext == ".afdesign") return "Affinity Designer";
            if (ext == ".afphoto") return "Affinity Photo";
            if (ext == ".afpub") return "Affinity Publisher";
            if (ext == ".af") return "Affinity Studio (.af)";
            if (ext == ".aftemplate") return "Affinity Template";
            return "Affinity Suite";
        }

        private static string DescribeCadOrDesign(string ext)
        {
            if (ext == ".rvt" || ext == ".rfa" || ext == ".rte") return "Autodesk Revit BIM";
            if (ext == ".skp") return "SketchUp 3D";
            if (ext == ".3dm") return "Rhinoceros 3D";
            if (ext == ".pln" || ext == ".pla" || ext == ".gsm") return "Graphisoft ArchiCAD";
            if (ext == ".dgn") return "MicroStation DGN";
            if (ext == ".sldprt" || ext == ".sldasm" || ext == ".slddrw") return "SOLIDWORKS CAD";
            if (ext == ".ipt" || ext == ".iam" || ext == ".idw") return "Autodesk Inventor";
            if (ext == ".max") return "Autodesk 3ds Max";
            if (ext == ".c4d") return "Cinema 4D";
            if (ext == ".blend") return "Blender 3D";
            if (ext == ".glb") return "glTF Binary 3D";
            if (ext == ".fbx") return "Autodesk FBX";
            if (ext == ".kra") return "Krita Document";
            if (ext == ".ora") return "OpenRaster";
            if (ext == ".sketch") return "Sketch Design";
            if (ext == ".xd") return "Adobe XD";
            if (ext == ".fig") return "Figma File";
            if (ext == ".procreate") return "Procreate Artwork";
            if (ext == ".xcf") return "GIMP Document";
            if (ext == ".clip") return "Clip Studio Paint";
            if (ext == ".abr") return "Photoshop Brush Library";
            return ext.TrimStart('.').ToUpperInvariant();
        }

        private static string DescribeDwgVersion(string tag)
        {
            if (tag == "AC1032") return "AutoCAD 2018–2026 (AC1032)";
            if (tag == "AC1027") return "AutoCAD 2013–2017 (AC1027)";
            if (tag == "AC1024") return "AutoCAD 2010–2012 (AC1024)";
            if (tag == "AC1021") return "AutoCAD 2007–2009 (AC1021)";
            if (tag == "AC1018") return "AutoCAD 2004–2006 (AC1018)";
            if (tag == "AC1015") return "AutoCAD 2000–2002 (AC1015)";
            if (tag == "AC1014") return "AutoCAD R14 (AC1014)";
            if (tag == "AC1012") return "AutoCAD R13 (AC1012)";
            return "AutoCAD DWG (" + tag + ")";
        }

        // ====================================================================
        // 1. NATIVE WINDOWS 10/11 DIRECT2D PDF / ILLUSTRATOR (.AI) RENDERER (0 KB!)
        // ====================================================================
        private static bool HasPdfHeader(string filePath)
        {
            try
            {
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    byte[] buf = new byte[1024];
                    int n = fs.Read(buf, 0, buf.Length);
                    if (n < 5) return false;
                    string s = Encoding.ASCII.GetString(buf, 0, n);
                    return s.IndexOf("%PDF-", StringComparison.Ordinal) >= 0;
                }
            }
            catch { return false; }
        }

        private static MethodInfo _asTaskGeneric;
        private static MethodInfo _asTaskAction;

        private static void EnsureWinRtAsyncHelpers()
        {
            if (_asTaskGeneric != null) return;
            Assembly wrAsm = Assembly.Load("System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
            Type extType = wrAsm.GetType("System.WindowsRuntimeSystemExtensions");
            foreach (MethodInfo m in extType.GetMethods(BindingFlags.Public | BindingFlags.Static))
            {
                if (m.Name != "AsTask") continue;
                ParameterInfo[] ps = m.GetParameters();
                if (ps.Length != 1) continue;
                if (m.IsGenericMethod && ps[0].ParameterType.Name == "IAsyncOperation`1" && _asTaskGeneric == null)
                    _asTaskGeneric = m;
                else if (!m.IsGenericMethod && ps[0].ParameterType.Name == "IAsyncAction" && _asTaskAction == null)
                    _asTaskAction = m;
            }
        }

        private static object AwaitWinRtOp(object asyncOp, Type resultType)
        {
            EnsureWinRtAsyncHelpers();
            Task task = (Task)_asTaskGeneric.MakeGenericMethod(resultType).Invoke(null, new object[] { asyncOp });
            task.GetAwaiter().GetResult();
            return task.GetType().GetProperty("Result").GetValue(task, null);
        }

        private static void AwaitWinRtAction(object asyncAction)
        {
            EnsureWinRtAsyncHelpers();
            Task task = (Task)_asTaskAction.Invoke(null, new object[] { asyncAction });
            task.GetAwaiter().GetResult();
        }

        private static byte[] TryDecodeWinRtPdf(string filePath, int maxDim, out string metaNote)
        {
            metaNote = "";
            try
            {
                Type storageFileType = Type.GetType("Windows.Storage.StorageFile, Windows.Storage, ContentType=WindowsRuntime");
                Type pdfDocType = Type.GetType("Windows.Data.Pdf.PdfDocument, Windows.Data.Pdf, ContentType=WindowsRuntime");
                Type renderOptsType = Type.GetType("Windows.Data.Pdf.PdfPageRenderOptions, Windows.Data.Pdf, ContentType=WindowsRuntime");
                Type rasType = Type.GetType("Windows.Storage.Streams.InMemoryRandomAccessStream, Windows.Storage.Streams, ContentType=WindowsRuntime");
                Type dataReaderType = Type.GetType("Windows.Storage.Streams.DataReader, Windows.Storage.Streams, ContentType=WindowsRuntime");
                if (storageFileType == null || pdfDocType == null || renderOptsType == null || rasType == null || dataReaderType == null)
                    return null;

                object sfOp = storageFileType.GetMethod("GetFileFromPathAsync", new Type[] { typeof(string) }).Invoke(null, new object[] { Path.GetFullPath(filePath) });
                object sf = AwaitWinRtOp(sfOp, storageFileType);
                if (sf == null) return null;

                MethodInfo loadMethod = null;
                foreach (MethodInfo m in pdfDocType.GetMethods(BindingFlags.Public | BindingFlags.Static))
                {
                    if (m.Name == "LoadFromFileAsync" && m.GetParameters().Length == 1) { loadMethod = m; break; }
                }
                if (loadMethod == null) return null;
                object docOp = loadMethod.Invoke(null, new object[] { sf });
                object doc = AwaitWinRtOp(docOp, pdfDocType);
                if (doc == null) return null;

                uint pageCount = Convert.ToUInt32(pdfDocType.GetProperty("PageCount").GetValue(doc, null));
                if (pageCount == 0) return null;

                object page = pdfDocType.GetMethod("GetPage", new Type[] { typeof(uint) }).Invoke(doc, new object[] { (uint)0 });
                if (page == null) return null;
                try
                {
                    object szObj = page.GetType().GetProperty("Size").GetValue(page, null);
                    double pw = Convert.ToDouble(szObj.GetType().GetProperty("Width").GetValue(szObj, null));
                    double ph = Convert.ToDouble(szObj.GetType().GetProperty("Height").GetValue(szObj, null));
                    if (pw <= 1) pw = 595;
                    if (ph <= 1) ph = 842;

                    // Convert WinRT DIPs (96 DPI) to physical mm
                    double wMm = pw * 25.4 / 96.0;
                    double hMm = ph * 25.4 / 96.0;
                    metaNote = string.Format(CultureInfo.InvariantCulture, "{0:0.#}×{1:0.#} mm · {2} artboard{3}", wMm, hMm, pageCount, pageCount == 1 ? "" : "s");

                    int targetMax = Math.Max(400, Math.Min(3200, maxDim > 0 ? maxDim : 2800));
                    double scale = Math.Min((double)targetMax / pw, (double)targetMax / ph);
                    uint dstW = (uint)Math.Max(64, Math.Min(3600, (int)Math.Round(pw * scale)));
                    uint dstH = (uint)Math.Max(64, Math.Min(3600, (int)Math.Round(ph * scale)));

                    object opts = Activator.CreateInstance(renderOptsType);
                    renderOptsType.GetProperty("DestinationWidth").SetValue(opts, dstW, null);
                    renderOptsType.GetProperty("DestinationHeight").SetValue(opts, dstH, null);

                    object ras = Activator.CreateInstance(rasType);
                    try
                    {
                        MethodInfo renderMethod = null;
                        foreach (MethodInfo m in page.GetType().GetMethods())
                        {
                            if (m.Name == "RenderToStreamAsync" && m.GetParameters().Length == 2) { renderMethod = m; break; }
                        }
                        if (renderMethod == null) return null;
                        object rAct = renderMethod.Invoke(page, new object[] { ras, opts });
                        AwaitWinRtAction(rAct);

                        ulong rawSz = Convert.ToUInt64(rasType.GetProperty("Size").GetValue(ras, null));
                        if (rawSz == 0 || rawSz > 32UL * 1024UL * 1024UL) return null;
                        uint len = (uint)rawSz;

                        rasType.GetMethod("Seek", new Type[] { typeof(ulong) }).Invoke(ras, new object[] { (ulong)0 });
                        object inStream = rasType.GetMethod("GetInputStreamAt", new Type[] { typeof(ulong) }).Invoke(ras, new object[] { (ulong)0 });
                        object dr = Activator.CreateInstance(dataReaderType, new object[] { inStream });
                        try
                        {
                            object loadOp = dataReaderType.GetMethod("LoadAsync", new Type[] { typeof(uint) }).Invoke(dr, new object[] { len });
                            AwaitWinRtOp(loadOp, typeof(uint));
                            byte[] outBytes = new byte[len];
                            dataReaderType.GetMethod("ReadBytes", new Type[] { typeof(byte[]) }).Invoke(dr, new object[] { outBytes });
                            return outBytes;
                        }
                        finally { IDisposable d = dr as IDisposable; if (d != null) d.Dispose(); }
                    }
                    finally { IDisposable d = ras as IDisposable; if (d != null) d.Dispose(); }
                }
                finally { IDisposable d = page as IDisposable; if (d != null) d.Dispose(); }
            }
            catch
            {
                return null;
            }
        }

        // High-DPI Direct2D viewport tile renderer for infinite-resolution .ai / .ait / .pdf zoom!
        public static byte[] TryDecodeWinRtPdfTile(string filePath, double sx, double sy, double sw, double sh, int dstW, int dstH)
        {
            try
            {
                if (!HasPdfHeader(filePath)) return null;
                if (sw <= 0.0001 || sh <= 0.0001) return null;
                sx = Math.Max(0.0, Math.Min(0.9999, sx));
                sy = Math.Max(0.0, Math.Min(0.9999, sy));
                sw = Math.Max(0.0001, Math.Min(1.0 - sx, sw));
                sh = Math.Max(0.0001, Math.Min(1.0 - sy, sh));
                uint wPx = (uint)Math.Max(32, Math.Min(3200, dstW));
                uint hPx = (uint)Math.Max(32, Math.Min(3200, dstH));

                Type storageFileType = Type.GetType("Windows.Storage.StorageFile, Windows.Storage, ContentType=WindowsRuntime");
                Type pdfDocType = Type.GetType("Windows.Data.Pdf.PdfDocument, Windows.Data.Pdf, ContentType=WindowsRuntime");
                Type renderOptsType = Type.GetType("Windows.Data.Pdf.PdfPageRenderOptions, Windows.Data.Pdf, ContentType=WindowsRuntime");
                Type rasType = Type.GetType("Windows.Storage.Streams.InMemoryRandomAccessStream, Windows.Storage.Streams, ContentType=WindowsRuntime");
                Type dataReaderType = Type.GetType("Windows.Storage.Streams.DataReader, Windows.Storage.Streams, ContentType=WindowsRuntime");
                if (storageFileType == null || pdfDocType == null || renderOptsType == null || rasType == null || dataReaderType == null)
                    return null;

                object sfOp = storageFileType.GetMethod("GetFileFromPathAsync", new Type[] { typeof(string) }).Invoke(null, new object[] { Path.GetFullPath(filePath) });
                object sf = AwaitWinRtOp(sfOp, storageFileType);
                if (sf == null) return null;

                MethodInfo loadMethod = null;
                foreach (MethodInfo m in pdfDocType.GetMethods(BindingFlags.Public | BindingFlags.Static))
                {
                    if (m.Name == "LoadFromFileAsync" && m.GetParameters().Length == 1) { loadMethod = m; break; }
                }
                if (loadMethod == null) return null;
                object docOp = loadMethod.Invoke(null, new object[] { sf });
                object doc = AwaitWinRtOp(docOp, pdfDocType);
                if (doc == null) return null;

                uint pageCount = Convert.ToUInt32(pdfDocType.GetProperty("PageCount").GetValue(doc, null));
                if (pageCount == 0) return null;

                object page = pdfDocType.GetMethod("GetPage", new Type[] { typeof(uint) }).Invoke(doc, new object[] { (uint)0 });
                if (page == null) return null;
                try
                {
                    object szObj = page.GetType().GetProperty("Size").GetValue(page, null);
                    double pw = Convert.ToDouble(szObj.GetType().GetProperty("Width").GetValue(szObj, null));
                    double ph = Convert.ToDouble(szObj.GetType().GetProperty("Height").GetValue(szObj, null));
                    if (pw <= 1 || ph <= 1) return null;

                    object opts = Activator.CreateInstance(renderOptsType);
                    PropertyInfo srcRectProp = renderOptsType.GetProperty("SourceRect");
                    if (srcRectProp == null) return null;
                    object srcRect = Activator.CreateInstance(srcRectProp.PropertyType, new object[] { sx * pw, sy * ph, sw * pw, sh * ph });
                    srcRectProp.SetValue(opts, srcRect, null);
                    renderOptsType.GetProperty("DestinationWidth").SetValue(opts, wPx, null);
                    renderOptsType.GetProperty("DestinationHeight").SetValue(opts, hPx, null);

                    object ras = Activator.CreateInstance(rasType);
                    try
                    {
                        MethodInfo renderMethod = null;
                        foreach (MethodInfo m in page.GetType().GetMethods())
                        {
                            if (m.Name == "RenderToStreamAsync" && m.GetParameters().Length == 2) { renderMethod = m; break; }
                        }
                        if (renderMethod == null) return null;
                        object rAct = renderMethod.Invoke(page, new object[] { ras, opts });
                        AwaitWinRtAction(rAct);

                        ulong rawSz = Convert.ToUInt64(rasType.GetProperty("Size").GetValue(ras, null));
                        if (rawSz == 0 || rawSz > 32UL * 1024UL * 1024UL) return null;
                        uint len = (uint)rawSz;

                        rasType.GetMethod("Seek", new Type[] { typeof(ulong) }).Invoke(ras, new object[] { (ulong)0 });
                        object inStream = rasType.GetMethod("GetInputStreamAt", new Type[] { typeof(ulong) }).Invoke(ras, new object[] { (ulong)0 });
                        object dr = Activator.CreateInstance(dataReaderType, new object[] { inStream });
                        try
                        {
                            object loadOp = dataReaderType.GetMethod("LoadAsync", new Type[] { typeof(uint) }).Invoke(dr, new object[] { len });
                            AwaitWinRtOp(loadOp, typeof(uint));
                            byte[] outBytes = new byte[len];
                            dataReaderType.GetMethod("ReadBytes", new Type[] { typeof(byte[]) }).Invoke(dr, new object[] { outBytes });
                            return outBytes;
                        }
                        finally { IDisposable d = dr as IDisposable; if (d != null) d.Dispose(); }
                    }
                    finally { IDisposable d = ras as IDisposable; if (d != null) d.Dispose(); }
                }
                finally { IDisposable d = page as IDisposable; if (d != null) d.Dispose(); }
            }
            catch
            {
                return null;
            }
        }

        // ====================================================================
        // 2. ADOBE XMP THUMBNAIL EXTRACTOR (InDesign, Illustrator, EPS, PSD)
        // ====================================================================
        private static byte[] TryExtractXmpThumbnail(string filePath, out string mime)
        {
            mime = "image/jpeg";
            try
            {
                byte[] best = null;
                long fileLen = new FileInfo(filePath).Length;
                long scanCap = Math.Min(fileLen, 48L * 1024L * 1024L);
                const int ChunkSize = 512 * 1024;
                const int Overlap = 128 * 1024;

                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    byte[] buf = new byte[ChunkSize];
                    long pos = 0;
                    while (pos < scanCap)
                    {
                        fs.Seek(pos, SeekOrigin.Begin);
                        int n = fs.Read(buf, 0, (int)Math.Min(ChunkSize, scanCap - pos));
                        if (n <= 0) break;
                        string chunk = Encoding.ASCII.GetString(buf, 0, n);

                        int searchFrom = 0;
                        while (searchFrom < chunk.Length)
                        {
                            int s1 = chunk.IndexOf("GImg:image>", searchFrom, StringComparison.OrdinalIgnoreCase);
                            if (s1 < 0) break;
                            int start = s1 + "GImg:image>".Length;
                            int end = chunk.IndexOf("</", start, StringComparison.Ordinal);
                            if (end < 0)
                            {
                                // Tag spans across chunk boundary — read extended tail directly
                                long absStart = pos + start;
                                byte[] extBuf = new byte[(int)Math.Min(4L * 1024L * 1024L, fileLen - absStart)];
                                fs.Seek(absStart, SeekOrigin.Begin);
                                int rn = fs.Read(extBuf, 0, extBuf.Length);
                                string tail = Encoding.ASCII.GetString(extBuf, 0, rn);
                                int e2 = tail.IndexOf("</", StringComparison.Ordinal);
                                if (e2 > 100)
                                {
                                    byte[] dec = DecodeAdobeBase64Image(tail.Substring(0, e2));
                                    if (dec != null && (best == null || dec.Length > best.Length)) best = dec;
                                }
                                break;
                            }
                            if (end - start > 100)
                            {
                                byte[] dec = DecodeAdobeBase64Image(chunk.Substring(start, end - start));
                                if (dec != null && (best == null || dec.Length > best.Length)) best = dec;
                            }
                            searchFrom = end + 2;
                        }

                        if (pos + n >= scanCap) break;
                        pos += (ChunkSize - Overlap);
                    }
                }

                if (best != null && best.Length > 100)
                {
                    mime = (best.Length >= 8 && best[0] == 0x89 && best[1] == 0x50) ? "image/png" : "image/jpeg";
                    return best;
                }
            }
            catch { }
            return null;
        }

        private static byte[] DecodeAdobeBase64Image(string raw)
        {
            try
            {
                if (string.IsNullOrEmpty(raw) || raw.Length > 8 * 1024 * 1024) return null;
                StringBuilder sb = new StringBuilder(raw.Length);
                for (int i = 0; i < raw.Length; i++)
                {
                    char c = raw[i];
                    if (c == '&')
                    {
                        int semi = raw.IndexOf(';', i);
                        if (semi > i && semi - i <= 8) { i = semi; continue; }
                    }
                    if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '+' || c == '/' || c == '=')
                        sb.Append(c);
                }
                if (sb.Length < 64) return null;
                byte[] b = Convert.FromBase64String(sb.ToString());
                if (b.Length > 32 && ((b[0] == 0xFF && b[1] == 0xD8) || (b[0] == 0x89 && b[1] == 0x50)))
                    return b;
            }
            catch { }
            return null;
        }

        // ====================================================================
        // 3. EPS / POSTSCRIPT DECODER (DOS Binary TIFF/WMF, XMP, EPSI Hex, Vector PS)
        // ====================================================================
        private static byte[] TryDecodeEps(string filePath, int maxDim, out string mime, out string tier, out string metaNote)
        {
            mime = "image/png";
            tier = "EPS";
            metaNote = "Encapsulated PostScript";

            // 3A. Binary DOS EPS Header (C5 D0 D3 C6) — embedded TIFF or WMF preview!
            try
            {
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (BinaryReader br = new BinaryReader(fs))
                {
                    if (fs.Length >= 32)
                    {
                        byte[] sig = br.ReadBytes(4);
                        if (sig[0] == 0xC5 && sig[1] == 0xD0 && sig[2] == 0xD3 && sig[3] == 0xC6)
                        {
                            br.ReadUInt32(); // psOffset
                            br.ReadUInt32(); // psLen
                            uint wmfOff = br.ReadUInt32();
                            uint wmfLen = br.ReadUInt32();
                            uint tifOff = br.ReadUInt32();
                            uint tifLen = br.ReadUInt32();

                            if (tifLen > 64 && tifLen <= 32U * 1024U * 1024U && (long)tifOff + tifLen <= fs.Length)
                            {
                                fs.Seek(tifOff, SeekOrigin.Begin);
                                byte[] tifBytes = br.ReadBytes((int)tifLen);
                                byte[] png = ConvertRasterBytesToPng(tifBytes);
                                if (png != null) { tier = "EPS-TIFF"; mime = "image/png"; metaNote = "DOS EPS (TIFF Preview)"; return png; }
                            }
                            if (wmfLen > 32 && wmfLen <= 16U * 1024U * 1024U && (long)wmfOff + wmfLen <= fs.Length)
                            {
                                fs.Seek(wmfOff, SeekOrigin.Begin);
                                byte[] wmfBytes = br.ReadBytes((int)wmfLen);
                                byte[] png = RenderMetafileBytesToPng(wmfBytes, maxDim);
                                if (png != null) { tier = "EPS-WMF"; mime = "image/png"; metaNote = "DOS EPS (WMF Vector)"; return png; }
                            }
                        }
                    }
                }
            }
            catch { }

            // 3B. Adobe XMP thumbnail embedded inside Illustrator-saved EPS
            byte[] xmp = TryExtractXmpThumbnail(filePath, out mime);
            if (xmp != null && xmp.Length > 0) { tier = "EPS-XMP"; metaNote = "Adobe EPS Preview"; return xmp; }

            // 3C. EPSI %%BeginPreview ASCII hex bitmap
            byte[] epsi = TryDecodeEpsiBeginPreview(filePath);
            if (epsi != null && epsi.Length > 0) { tier = "EPSI-Bitmap"; mime = "image/png"; metaNote = "EPSI Preview"; return epsi; }

            // 3D. Pure-C# PostScript vector path renderer
            byte[] vec = TryRenderPostScriptVector(filePath, maxDim, out metaNote);
            if (vec != null && vec.Length > 0) { tier = "EPS-Vector"; mime = "image/png"; return vec; }

            return null;
        }

        private static byte[] TryDecodeEpsiBeginPreview(string filePath)
        {
            try
            {
                if (new FileInfo(filePath).Length > 24L * 1024L * 1024L) return null;
                using (StreamReader sr = new StreamReader(filePath, Encoding.ASCII))
                {
                    string line;
                    int linesRead = 0;
                    while ((line = sr.ReadLine()) != null && linesRead++ < 8000)
                    {
                        if (!line.StartsWith("%%BeginPreview:", StringComparison.OrdinalIgnoreCase)) continue;
                        string[] parts = line.Substring(15).Trim().Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length < 4) return null;
                        int w = int.Parse(parts[0], CultureInfo.InvariantCulture);
                        int h = int.Parse(parts[1], CultureInfo.InvariantCulture);
                        int depth = int.Parse(parts[2], CultureInfo.InvariantCulture);
                        int hexLines = int.Parse(parts[3], CultureInfo.InvariantCulture);
                        if (w <= 0 || h <= 0 || w > 4096 || h > 4096 || (depth != 1 && depth != 2 && depth != 4 && depth != 8)) return null;

                        StringBuilder hex = new StringBuilder();
                        for (int i = 0; i < hexLines + 50; i++)
                        {
                            string hl = sr.ReadLine();
                            if (hl == null || hl.StartsWith("%%EndPreview", StringComparison.OrdinalIgnoreCase)) break;
                            for (int c = 0; c < hl.Length; c++)
                            {
                                char ch = hl[c];
                                if ((ch >= '0' && ch <= '9') || (ch >= 'a' && ch <= 'f') || (ch >= 'A' && ch <= 'F'))
                                    hex.Append(ch);
                            }
                        }
                        byte[] raw = new byte[hex.Length / 2];
                        for (int i = 0; i < raw.Length; i++)
                            raw[i] = Convert.ToByte(hex.ToString(i * 2, 2), 16);

                        int rowBytes = (w * depth + 7) / 8;
                        if (raw.Length < rowBytes * h) return null;
                        byte[] bgra = new byte[w * h * 4];
                        for (int y = 0; y < h; y++)
                        {
                            for (int x = 0; x < w; x++)
                            {
                                byte gray = 255;
                                if (depth == 1)
                                {
                                    int bit = (raw[y * rowBytes + (x >> 3)] >> (7 - (x & 7))) & 1;
                                    gray = bit == 1 ? (byte)0 : (byte)255; // EPSI 1=black, 0=white
                                }
                                else if (depth == 8)
                                {
                                    gray = (byte)(255 - raw[y * rowBytes + x]);
                                }
                                else if (depth == 4)
                                {
                                    int nib = (raw[y * rowBytes + (x >> 1)] >> ((x & 1) == 0 ? 4 : 0)) & 0x0F;
                                    gray = (byte)(255 - nib * 17);
                                }
                                int o = (y * w + x) * 4;
                                bgra[o] = gray; bgra[o + 1] = gray; bgra[o + 2] = gray; bgra[o + 3] = 255;
                            }
                        }
                        return EncodeBgraToPng(bgra, w, h);
                    }
                }
            }
            catch { }
            return null;
        }

        // Pure-C# Basic PostScript / EPS Vector Path Previewer (handles Illustrator/Corel ASCII EPS paths!)
        private static byte[] TryRenderPostScriptVector(string filePath, int maxDim, out string metaNote)
        {
            metaNote = "EPS Vector";
            try
            {
                long len = new FileInfo(filePath).Length;
                if (len > 12L * 1024L * 1024L) return null;
                string text = File.ReadAllText(filePath, Encoding.GetEncoding(1252));
                if (text.IndexOf("%!PS", StringComparison.Ordinal) < 0) return null;

                double minX = 0, minY = 0, maxX = 595, maxY = 842;
                bool hasBBox = false;
                Match mb = Regex.Match(text, @"%%(?:HiRes)?BoundingBox:\s*([-+]?\d*\.?\d+)\s+([-+]?\d*\.?\d+)\s+([-+]?\d*\.?\d+)\s+([-+]?\d*\.?\d+)");
                if (mb.Success)
                {
                    minX = ParseDbl(mb.Groups[1].Value);
                    minY = ParseDbl(mb.Groups[2].Value);
                    maxX = ParseDbl(mb.Groups[3].Value);
                    maxY = ParseDbl(mb.Groups[4].Value);
                    if (maxX > minX + 1 && maxY > minY + 1) hasBBox = true;
                }
                if (!hasBBox) return null;

                double bw = maxX - minX, bh = maxY - minY;
                double wMm = bw * 25.4 / 72.0, hMm = bh * 25.4 / 72.0;
                metaNote = string.Format(CultureInfo.InvariantCulture, "EPS Vector · {0:0.#}×{1:0.#} mm", wMm, hMm);

                int target = Math.Max(600, Math.Min(1800, maxDim > 0 ? maxDim : 1600));
                double sc = Math.Min((target - 40) / bw, (target - 40) / bh);
                int imgW = Math.Max(120, (int)Math.Round(bw * sc) + 40);
                int imgH = Math.Max(120, (int)Math.Round(bh * sc) + 40);

                // Parse simple PS drawing tokens after %%EndProlog / %%EndSetup
                int bodyStart = text.IndexOf("%%EndSetup", StringComparison.Ordinal);
                if (bodyStart < 0) bodyStart = text.IndexOf("%%EndProlog", StringComparison.Ordinal);
                if (bodyStart < 0) bodyStart = 0;

                int drawnOps = 0;
                using (Bitmap bmp = new Bitmap(imgW, imgH, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.Clear(System.Drawing.Color.White);

                    List<double> numStack = new List<double>();
                    GraphicsPath path = new GraphicsPath();
                    float curX = 0, curY = 0;
                    bool hasCur = false;
                    System.Drawing.Color fillCol = System.Drawing.Color.FromArgb(255, 28, 30, 36);
                    System.Drawing.Color strokeCol = System.Drawing.Color.FromArgb(255, 28, 30, 36);
                    float lineW = 1.2f;

                    Func<double, float> tx = delegate(double x) { return (float)(20.0 + (x - minX) * sc); };
                    Func<double, float> ty = delegate(double y) { return (float)(imgH - 20.0 - (y - minY) * sc); };

                    string body = text.Substring(bodyStart);
                    int i = 0;
                    while (i < body.Length && drawnOps < 100000)
                    {
                        char c = body[i];
                        if (c == '%') { while (i < body.Length && body[i] != '\n' && body[i] != '\r') i++; continue; }
                        if (c == '(') { int d = 1; i++; while (i < body.Length && d > 0) { if (body[i] == '\\') i += 2; else { if (body[i] == '(') d++; else if (body[i] == ')') d--; i++; } } continue; }
                        if (char.IsWhiteSpace(c) || c == '[' || c == ']' || c == '{' || c == '}') { i++; continue; }

                        int s0 = i;
                        while (i < body.Length && !char.IsWhiteSpace(body[i]) && body[i] != '%' && body[i] != '(' && body[i] != '[' && body[i] != ']' && body[i] != '{' && body[i] != '}') i++;
                        string tok = body.Substring(s0, i - s0);

                        double num;
                        if (double.TryParse(tok, NumberStyles.Float, CultureInfo.InvariantCulture, out num))
                        {
                            if (numStack.Count > 16) numStack.RemoveAt(0);
                            numStack.Add(num);
                            continue;
                        }

                        int cnt = numStack.Count;
                        if ((tok == "moveto" || tok == "m") && cnt >= 2)
                        {
                            curX = tx(numStack[cnt - 2]); curY = ty(numStack[cnt - 1]);
                            path.StartFigure(); hasCur = true; numStack.Clear();
                        }
                        else if ((tok == "lineto" || tok == "l" || tok == "L") && cnt >= 2)
                        {
                            float nx = tx(numStack[cnt - 2]), ny = ty(numStack[cnt - 1]);
                            if (hasCur) path.AddLine(curX, curY, nx, ny);
                            curX = nx; curY = ny; hasCur = true; numStack.Clear();
                        }
                        else if ((tok == "curveto" || tok == "c" || tok == "C") && cnt >= 6)
                        {
                            float x1 = tx(numStack[cnt - 6]), y1 = ty(numStack[cnt - 5]);
                            float x2 = tx(numStack[cnt - 4]), y2 = ty(numStack[cnt - 3]);
                            float x3 = tx(numStack[cnt - 2]), y3 = ty(numStack[cnt - 1]);
                            if (hasCur) path.AddBezier(curX, curY, x1, y1, x2, y2, x3, y3);
                            curX = x3; curY = y3; hasCur = true; numStack.Clear();
                        }
                        else if ((tok == "re" || tok == "rectfill" || tok == "rectstroke") && cnt >= 4)
                        {
                            double rx = numStack[cnt - 4], ry = numStack[cnt - 3], rw = numStack[cnt - 2], rh = numStack[cnt - 1];
                            float px1 = Math.Min(tx(rx), tx(rx + rw)), py1 = Math.Min(ty(ry), ty(ry + rh));
                            float pw = Math.Abs((float)(rw * sc)), ph = Math.Abs((float)(rh * sc));
                            if (tok == "rectfill") { using (SolidBrush br = new SolidBrush(fillCol)) g.FillRectangle(br, px1, py1, pw, ph); drawnOps++; }
                            else if (tok == "rectstroke") { using (System.Drawing.Pen pn = new System.Drawing.Pen(strokeCol, lineW)) g.DrawRectangle(pn, px1, py1, pw, ph); drawnOps++; }
                            else path.AddRectangle(new RectangleF(px1, py1, pw, ph));
                            numStack.Clear();
                        }
                        else if (tok == "closepath" || tok == "h") { try { path.CloseFigure(); } catch { } numStack.Clear(); }
                        else if ((tok == "setrgbcolor" || tok == "rg" || tok == "RG" || tok == "Xa" || tok == "XA") && cnt >= 3)
                        {
                            System.Drawing.Color col = System.Drawing.Color.FromArgb(255, ClampByte(numStack[cnt - 3] * 255), ClampByte(numStack[cnt - 2] * 255), ClampByte(numStack[cnt - 1] * 255));
                            if (tok == "RG" || tok == "XA") strokeCol = col; else { fillCol = col; strokeCol = col; }
                            numStack.Clear();
                        }
                        else if ((tok == "setcmykcolor" || tok == "k" || tok == "K") && cnt >= 4)
                        {
                            double cc = numStack[cnt - 4], mm = numStack[cnt - 3], yy = numStack[cnt - 2], kk = numStack[cnt - 1];
                            System.Drawing.Color col = System.Drawing.Color.FromArgb(255,
                                ClampByte(255.0 * (1 - cc) * (1 - kk)),
                                ClampByte(255.0 * (1 - mm) * (1 - kk)),
                                ClampByte(255.0 * (1 - yy) * (1 - kk)));
                            if (tok == "K") strokeCol = col; else { fillCol = col; strokeCol = col; }
                            numStack.Clear();
                        }
                        else if ((tok == "setgray" || tok == "g" || tok == "G") && cnt >= 1)
                        {
                            byte gv = ClampByte(numStack[cnt - 1] * 255);
                            System.Drawing.Color col = System.Drawing.Color.FromArgb(255, gv, gv, gv);
                            if (tok == "G") strokeCol = col; else { fillCol = col; strokeCol = col; }
                            numStack.Clear();
                        }
                        else if ((tok == "setlinewidth" || tok == "w") && cnt >= 1)
                        {
                            lineW = Math.Max(0.75f, (float)(numStack[cnt - 1] * sc));
                            numStack.Clear();
                        }
                        else if (tok == "fill" || tok == "eofill" || tok == "f" || tok == "F" || tok == "f*")
                        {
                            if (path.PointCount > 1)
                            {
                                path.FillMode = (tok == "eofill" || tok == "f*") ? FillMode.Alternate : FillMode.Winding;
                                using (SolidBrush br = new SolidBrush(fillCol)) g.FillPath(br, path);
                                drawnOps++;
                            }
                            path.Reset(); hasCur = false; numStack.Clear();
                        }
                        else if (tok == "stroke" || tok == "S" || tok == "s")
                        {
                            if (tok == "s") try { path.CloseFigure(); } catch { }
                            if (path.PointCount > 1)
                            {
                                using (System.Drawing.Pen pn = new System.Drawing.Pen(strokeCol, lineW)) g.DrawPath(pn, path);
                                drawnOps++;
                            }
                            path.Reset(); hasCur = false; numStack.Clear();
                        }
                        else if (tok == "B" || tok == "b" || tok == "B*" || tok == "b*")
                        {
                            if (tok == "b" || tok == "b*") try { path.CloseFigure(); } catch { }
                            if (path.PointCount > 1)
                            {
                                using (SolidBrush br = new SolidBrush(fillCol)) g.FillPath(br, path);
                                using (System.Drawing.Pen pn = new System.Drawing.Pen(strokeCol, lineW)) g.DrawPath(pn, path);
                                drawnOps++;
                            }
                            path.Reset(); hasCur = false; numStack.Clear();
                        }
                        else if (tok == "newpath" || tok == "n" || tok == "N") { path.Reset(); hasCur = false; numStack.Clear(); }
                        else { numStack.Clear(); }
                    }
                    path.Dispose();
                    if (drawnOps == 0) return null;
                    using (MemoryStream ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); return ms.ToArray(); }
                }
            }
            catch { return null; }
        }

        // ====================================================================
        // 4. PHOTOSHOP PSD (v1) + PSB LARGE DOCUMENT (v2) + 8/16-BIT + CMYK + INDEXED
        // ====================================================================
        private static byte[] TryDecodePsdOrPsb(string filePath, out string mime, out string metaNote)
        {
            mime = "image/png";
            metaNote = "Adobe Photoshop";
            try
            {
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (BinaryReader br = new BinaryReader(fs))
                {
                    if (fs.Length < 34) return null;
                    byte[] sig = br.ReadBytes(4);
                    if (sig[0] != '8' || sig[1] != 'B' || sig[2] != 'P' || sig[3] != 'S') return null;
                    int version = ReadBE16(br);
                    if (version != 1 && version != 2) return null; // 1=PSD, 2=PSB
                    bool isPsb = (version == 2);
                    br.ReadBytes(6);
                    int channels = ReadBE16(br);
                    int height = (int)ReadBE32(br);
                    int width = (int)ReadBE32(br);
                    int depth = ReadBE16(br);
                    int colorMode = ReadBE16(br); // 1=Gray, 2=Indexed, 3=RGB, 4=CMYK
                    if (channels < 1 || channels > 56 || width <= 0 || height <= 0) return null;

                    string cmLabel = colorMode == 4 ? "CMYK" : (colorMode == 3 ? "RGB" : (colorMode == 1 ? "Gray" : (colorMode == 2 ? "Indexed" : "Mode " + colorMode)));
                    metaNote = string.Format(CultureInfo.InvariantCulture, "{0} · {1} {2}-bit ({3} ch)", isPsb ? "PSB" : "PSD", cmLabel, depth, channels);

                    uint colorDataLen = ReadBE32(br);
                    if (fs.Position + colorDataLen > fs.Length) return null;
                    byte[] palette = null;
                    if (colorMode == 2 && colorDataLen == 768) palette = br.ReadBytes(768);
                    else fs.Seek(colorDataLen, SeekOrigin.Current);

                    // Image Resources Section (extract embedded JPEG preview 1036/1033 as fast fallback)
                    uint resLen = ReadBE32(br);
                    long resEnd = Math.Min(fs.Length, fs.Position + resLen);
                    byte[] embeddedJpg = null;
                    while (fs.Position + 12 <= resEnd)
                    {
                        byte[] rSig = br.ReadBytes(4);
                        if (rSig.Length < 4 || rSig[0] != '8' || rSig[1] != 'B' || rSig[2] != 'I' || rSig[3] != 'M') break;
                        int resId = ReadBE16(br);
                        byte nameLen = br.ReadByte();
                        int namePad = ((nameLen + 1) % 2 == 0) ? nameLen : (nameLen + 1);
                        if (fs.Position + namePad + 4 > resEnd) break;
                        fs.Seek(namePad, SeekOrigin.Current);
                        uint dataLen = ReadBE32(br);
                        long nextPos = fs.Position + dataLen + (dataLen % 2);
                        if (nextPos > resEnd || nextPos < fs.Position) break;
                        if ((resId == 1036 || resId == 1033) && dataLen > 28 && dataLen <= 32U * 1024U * 1024U)
                        {
                            fs.Seek(28, SeekOrigin.Current);
                            embeddedJpg = br.ReadBytes((int)(dataLen - 28));
                        }
                        fs.Seek(nextPos, SeekOrigin.Begin);
                    }
                    fs.Seek(resEnd, SeekOrigin.Begin);

                    // Skip Layer & Mask Info (32-bit for PSD, 64-bit for PSB!)
                    if (isPsb)
                    {
                        if (fs.Position + 8 <= fs.Length)
                        {
                            ulong layerLen = ReadBE64(br);
                            if ((long)layerLen >= 0 && fs.Position + (long)layerLen <= fs.Length)
                                fs.Seek((long)layerLen, SeekOrigin.Current);
                        }
                    }
                    else if (fs.Position + 4 <= fs.Length)
                    {
                        uint layerLen = ReadBE32(br);
                        if (fs.Position + layerLen <= fs.Length) fs.Seek(layerLen, SeekOrigin.Current);
                    }

                    // Full composite decode for 8-bit & 16-bit RGB/RGBA/Gray/CMYK/Indexed (<= 7000px)
                    if ((depth == 8 || depth == 16) && width <= 7000 && height <= 7000 && (long)width * height <= 36000000L &&
                        (colorMode == 1 || colorMode == 2 || colorMode == 3 || colorMode == 4) && fs.Position + 2 < fs.Length)
                    {
                        int comp = ReadBE16(br); // 0=Raw, 1=RLE PackBits
                        if (comp == 0 || comp == 1)
                        {
                            int planeCount = Math.Min(channels, 4);
                            int bytesPerSample = depth / 8;
                            int rowByteLen = width * bytesPerSample;
                            int planeBytes = rowByteLen * height;
                            byte[][] planes = new byte[planeCount][];
                            bool okPlanes = true;

                            if (comp == 0)
                            {
                                for (int c = 0; c < planeCount; c++)
                                {
                                    planes[c] = br.ReadBytes(planeBytes);
                                    if (planes[c].Length < planeBytes) { okPlanes = false; break; }
                                }
                            }
                            else
                            {
                                long rowCount = (long)channels * height;
                                if (rowCount <= 0 || rowCount > 800000L) okPlanes = false;
                                else
                                {
                                    int[] rowLens = new int[(int)rowCount];
                                    for (int r = 0; r < rowLens.Length; r++)
                                        rowLens[r] = isPsb ? (int)ReadBE32(br) : ReadBE16(br);
                                    for (int c = 0; c < planeCount; c++)
                                    {
                                        byte[] p = new byte[planeBytes];
                                        for (int y = 0; y < height; y++)
                                        {
                                            int rl = rowLens[c * height + y];
                                            if (rl < 0 || rl > rowByteLen * 2 + 64) { okPlanes = false; break; }
                                            byte[] srcRow = br.ReadBytes(rl);
                                            UnpackBits(srcRow, p, y * rowByteLen, rowByteLen);
                                        }
                                        if (!okPlanes) break;
                                        planes[c] = p;
                                    }
                                }
                            }

                            if (okPlanes)
                            {
                                byte[] png = ComposePsdPlanesToPng(width, height, depth, colorMode, planeCount, planes, palette);
                                if (png != null) { mime = "image/png"; return png; }
                            }
                        }
                    }

                    if (embeddedJpg != null && embeddedJpg.Length > 100)
                    {
                        mime = "image/jpeg";
                        return embeddedJpg;
                    }
                }
            }
            catch { }
            return null;
        }

        private static void UnpackBits(byte[] src, byte[] dst, int dstOff, int count)
        {
            int si = 0, di = 0;
            while (si < src.Length && di < count)
            {
                sbyte n = (sbyte)src[si++];
                if (n >= 0)
                {
                    int len = Math.Min(n + 1, Math.Min(src.Length - si, count - di));
                    Buffer.BlockCopy(src, si, dst, dstOff + di, len);
                    si += len; di += len;
                }
                else if (n != -128)
                {
                    if (si >= src.Length) break;
                    byte val = src[si++];
                    int len = Math.Min(1 - n, count - di);
                    for (int k = 0; k < len; k++) dst[dstOff + di + k] = val;
                    di += len;
                }
            }
        }

        private static byte[] ComposePsdPlanesToPng(int w, int h, int depth, int colorMode, int planeCount, byte[][] planes, byte[] palette)
        {
            int stride = w * 4;
            byte[] bgra = new byte[stride * h];
            int total = w * h;
            int step = depth == 16 ? 2 : 1; // For 16-bit big-endian, high byte at index*2 is 8-bit sample!
            for (int i = 0; i < total; i++)
            {
                int idx = i * step;
                byte r = 0, g = 0, b = 0, a = 255;
                if (colorMode == 1)
                {
                    r = g = b = planes[0][idx];
                    if (planeCount >= 2) a = planes[1][idx];
                }
                else if (colorMode == 2 && palette != null)
                {
                    int pi = planes[0][idx];
                    r = palette[pi]; g = palette[256 + pi]; b = palette[512 + pi];
                }
                else if (colorMode == 3 && planeCount >= 3)
                {
                    r = planes[0][idx]; g = planes[1][idx]; b = planes[2][idx];
                    if (planeCount >= 4) a = planes[3][idx];
                }
                else if (colorMode == 4 && planeCount >= 4)
                {
                    float c = 1f - planes[0][idx] / 255f;
                    float m = 1f - planes[1][idx] / 255f;
                    float y = 1f - planes[2][idx] / 255f;
                    float k = 1f - planes[3][idx] / 255f;
                    r = (byte)(255f * (1f - c) * (1f - k));
                    g = (byte)(255f * (1f - m) * (1f - k));
                    b = (byte)(255f * (1f - y) * (1f - k));
                }
                int o = i * 4;
                bgra[o] = b; bgra[o + 1] = g; bgra[o + 2] = r; bgra[o + 3] = a;
            }
            return EncodeBgraToPng(bgra, w, h);
        }

        // ====================================================================
        // 5. UNIVERSAL ZIP CONTAINER PREVIEWER (CorelDRAW X4+, Fusion 360 F3D/F3Z,
        //    IDML, DWFx, 3MF, Krita, OpenRaster, Sketch, Adobe XD, Figma, Procreate)
        // ====================================================================
        private static bool IsZipFile(string filePath)
        {
            try
            {
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    byte[] h = new byte[4];
                    return fs.Read(h, 0, 4) == 4 && h[0] == 0x50 && h[1] == 0x4B && (h[2] == 0x03 || h[2] == 0x05);
                }
            }
            catch { return false; }
        }

        private static byte[] TryDecodeZipContainerPreview(string filePath, string ext, int maxDim, out string mime, out string metaNote)
        {
            mime = "image/png";
            metaNote = DescribeCadOrDesign(ext);
            try
            {
                if (new FileInfo(filePath).Length > 250L * 1024L * 1024L) return null;
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Read, false))
                {
                    ZipArchiveEntry bestEntry = null;
                    int bestScore = -1;
                    long bestLen = -1;
                    ZipArchiveEntry xmpEntry = null;
                    ZipArchiveEntry model3mf = null;

                    foreach (ZipArchiveEntry entry in zip.Entries)
                    {
                        if (entry.Length <= 32 || entry.Length > 24L * 1024L * 1024L) continue;
                        string fn = entry.FullName.Replace('\\', '/');
                        string low = fn.ToLowerInvariant();

                        if (low.EndsWith("metadata.xml") || low.EndsWith(".xmp")) xmpEntry = entry;
                        if (ext == ".3mf" && low.EndsWith(".model")) model3mf = entry;

                        bool isImg = low.EndsWith(".png") || low.EndsWith(".jpg") || low.EndsWith(".jpeg") || low.EndsWith(".bmp") || low.EndsWith(".tif") || low.EndsWith(".webp");
                        if (!isImg) continue;

                        int score = 10;
                        if (low.Contains("mergedimage")) score = 100;
                        else if (low.Contains("preview")) score = 90;
                        else if (low.Contains("thumbnail")) score = 85;
                        else if (low.Contains("page1") || low.Contains("quicklook")) score = 80;
                        else if (low.Contains("thumb")) score = 75;

                        if (score > bestScore || (score == bestScore && entry.Length > bestLen))
                        {
                            bestScore = score;
                            bestLen = entry.Length;
                            bestEntry = entry;
                        }
                    }

                    if (bestEntry != null)
                    {
                        byte[] raw = ReadZipEntryBytes(bestEntry, 24 * 1024 * 1024);
                        if (raw != null && raw.Length > 32)
                        {
                            string low = bestEntry.FullName.ToLowerInvariant();
                            if (low.EndsWith(".png")) { mime = "image/png"; return raw; }
                            if (low.EndsWith(".jpg") || low.EndsWith(".jpeg")) { mime = "image/jpeg"; return raw; }
                            if (low.EndsWith(".webp")) { mime = "image/webp"; return raw; }
                            byte[] png = ConvertRasterBytesToPng(raw);
                            if (png != null) { mime = "image/png"; return png; }
                        }
                    }

                    // IDML / XML XMP base64 fallback
                    if (xmpEntry != null && xmpEntry.Length <= 8L * 1024L * 1024L)
                    {
                        byte[] xraw = ReadZipEntryBytes(xmpEntry, 8 * 1024 * 1024);
                        string xs = Encoding.UTF8.GetString(xraw);
                        int s1 = xs.IndexOf("GImg:image>", StringComparison.OrdinalIgnoreCase);
                        if (s1 >= 0)
                        {
                            int st = s1 + "GImg:image>".Length;
                            int en = xs.IndexOf("</", st, StringComparison.Ordinal);
                            if (en > st)
                            {
                                byte[] dec = DecodeAdobeBase64Image(xs.Substring(st, en - st));
                                if (dec != null) { mime = (dec.Length >= 4 && dec[0] == 0x89 && dec[1] == 0x50) ? "image/png" : "image/jpeg"; return dec; }
                            }
                        }
                    }

                    // 3MF XML 3D mesh render fallback if archive had no thumbnail!
                    if (model3mf != null && model3mf.Length <= 32L * 1024L * 1024L)
                    {
                        byte[] mraw = ReadZipEntryBytes(model3mf, 32 * 1024 * 1024);
                        byte[] r3d = Render3mfModelXml(Encoding.UTF8.GetString(mraw), maxDim, out metaNote);
                        if (r3d != null) { mime = "image/png"; return r3d; }
                    }
                }
            }
            catch { }
            return null;
        }

        private static byte[] ReadZipEntryBytes(ZipArchiveEntry entry, int maxBytes)
        {
            using (Stream s = entry.Open())
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] buf = new byte[16384];
                int n, total = 0;
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    total += n;
                    if (total > maxBytes) return null;
                    ms.Write(buf, 0, n);
                }
                return ms.ToArray();
            }
        }

        // ====================================================================
        // 6. CLASSIC CORELDRAW RIFF (.CDR / .CMX / .CCX) DISP BITMAP EXTRACTOR
        // ====================================================================
        private static byte[] TryDecodeCorelRiff(string filePath, out string mime, out string metaNote)
        {
            mime = "image/png";
            metaNote = "CorelDRAW (RIFF)";
            try
            {
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (BinaryReader br = new BinaryReader(fs))
                {
                    if (fs.Length < 20) return null;
                    string riff = Encoding.ASCII.GetString(br.ReadBytes(4));
                    if (riff != "RIFF") return null;
                    br.ReadUInt32(); // total size
                    string form = Encoding.ASCII.GetString(br.ReadBytes(4));
                    metaNote = "Corel " + form.Trim();

                    long scanLimit = Math.Min(fs.Length, 16L * 1024L * 1024L);
                    while (fs.Position + 8 <= scanLimit)
                    {
                        string id = Encoding.ASCII.GetString(br.ReadBytes(4));
                        uint sz = br.ReadUInt32();
                        long dataStart = fs.Position;
                        long next = dataStart + sz + (sz % 2);
                        if (next <= dataStart || next > fs.Length) break;

                        if (id == "DISP" && sz > 44 && sz < 16U * 1024U * 1024U)
                        {
                            uint clipType = br.ReadUInt32(); // 8 = CF_DIB
                            if (clipType == 8)
                            {
                                byte[] dib = br.ReadBytes((int)(sz - 4));
                                byte[] png = DibToPng(dib);
                                if (png != null) return png;
                            }
                        }
                        else if (id == "LIST" && sz >= 4)
                        {
                            string listType = Encoding.ASCII.GetString(br.ReadBytes(4));
                            if (listType == "INFO" || listType == "DISP" || listType == "cmpr")
                            {
                                // Step into LIST
                                continue;
                            }
                        }
                        fs.Seek(next, SeekOrigin.Begin);
                    }
                }
            }
            catch { }
            return null;
        }

        // ====================================================================
        // 7. AUTOCAD DWG / DWT NATIVE BINARY THUMBNAIL EXTRACTOR (R13–2026!)
        // ====================================================================
        private static byte[] TryDecodeDwg(string filePath, int maxDim, out string mime, out string metaNote)
        {
            mime = "image/png";
            metaNote = "AutoCAD DWG";
            try
            {
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (BinaryReader br = new BinaryReader(fs))
                {
                    if (fs.Length < 64) return null;
                    string ver = Encoding.ASCII.GetString(br.ReadBytes(6));
                    if (!ver.StartsWith("AC10", StringComparison.Ordinal)) return null;
                    metaNote = DescribeDwgVersion(ver);

                    // Header byte 13..16 holds exact Image Seeker offset (LE uint32)
                    fs.Seek(13, SeekOrigin.Begin);
                    uint imgSeeker = br.ReadUInt32();
                    long sentinelPos = -1;
                    if (imgSeeker > 0 && imgSeeker + 32 < fs.Length)
                    {
                        fs.Seek(imgSeeker, SeekOrigin.Begin);
                        byte[] sCheck = br.ReadBytes(16);
                        if (BytesEqual(sCheck, DwgThumbSentinel)) sentinelPos = imgSeeker;
                    }
                    // Fallback: scan first 4 MB for sentinel if header offset differed
                    if (sentinelPos < 0)
                    {
                        sentinelPos = FindPatternInStream(fs, DwgThumbSentinel, Math.Min(fs.Length, 4L * 1024L * 1024L));
                    }
                    if (sentinelPos < 0) return null;

                    fs.Seek(sentinelPos + 16, SeekOrigin.Begin);
                    uint overallSize = br.ReadUInt32();
                    byte numImages = br.ReadByte();
                    if (numImages == 0 || numImages > 16) return null;

                    long bestBmpOff = -1, bestBmpLen = 0;
                    long bestWmfOff = -1, bestWmfLen = 0;
                    long bestPngOff = -1, bestPngLen = 0;

                    for (int i = 0; i < numImages; i++)
                    {
                        byte code = br.ReadByte();
                        uint start = br.ReadUInt32();
                        uint size = br.ReadUInt32();
                        if (size == 0 || size > 16U * 1024U * 1024U) continue;
                        if (code == 6) { bestPngOff = start; bestPngLen = size; }
                        else if (code == 2) { bestBmpOff = start; bestBmpLen = size; }
                        else if (code == 3) { bestWmfOff = start; bestWmfLen = size; }
                    }

                    // Prefer Type 6 PNG (AutoCAD 2013+ high-res!), then Type 2 BMP DIB, then Type 3 WMF
                    if (bestPngOff > 0 && bestPngOff + bestPngLen <= fs.Length)
                    {
                        fs.Seek(bestPngOff, SeekOrigin.Begin);
                        byte[] png = br.ReadBytes((int)bestPngLen);
                        if (png.Length > 8 && png[0] == 0x89 && png[1] == 0x50) { mime = "image/png"; return png; }
                    }
                    if (bestBmpOff > 0 && bestBmpOff + bestBmpLen <= fs.Length)
                    {
                        fs.Seek(bestBmpOff, SeekOrigin.Begin);
                        byte[] dib = br.ReadBytes((int)bestBmpLen);
                        byte[] png = DibToPng(dib);
                        if (png != null) { mime = "image/png"; return png; }
                    }
                    if (bestWmfOff > 0 && bestWmfOff + bestWmfLen <= fs.Length)
                    {
                        fs.Seek(bestWmfOff, SeekOrigin.Begin);
                        byte[] wmf = br.ReadBytes((int)bestWmfLen);
                        byte[] png = RenderMetafileBytesToPng(wmf, maxDim);
                        if (png != null) { mime = "image/png"; return png; }
                    }
                }
            }
            catch { }
            return null;
        }

        // ====================================================================
        // 8. AUTOCAD DXF REAL 2D VECTOR CAD RENDERER (Pure C#, High-DPI Anti-Aliased!)
        // ====================================================================
        private struct DxfSeg { public double X1, Y1, X2, Y2; public int Aci; }
        private struct DxfArc { public double Cx, Cy, R, StartDeg, EndDeg; public int Aci; }
        private struct DxfTxt { public double X, Y, H; public string Text; public int Aci; }

        private static byte[] TryDecodeDxf(string filePath, int maxDim, out string mime, out string metaNote)
        {
            mime = "image/png";
            metaNote = "AutoCAD DXF";
            try
            {
                if (new FileInfo(filePath).Length > 80L * 1024L * 1024L) return null;

                List<DxfSeg> segs = new List<DxfSeg>();
                List<DxfArc> arcs = new List<DxfArc>();
                List<DxfTxt> txts = new List<DxfTxt>();
                int entityCount = 0;

                using (StreamReader sr = new StreamReader(filePath, Encoding.UTF8, true))
                {
                    bool inEntities = false;
                    string curType = null;
                    int curAci = 7;
                    double x1 = 0, y1 = 0, x2 = 0, y2 = 0, x3 = 0, y3 = 0, x4 = 0, y4 = 0;
                    double rad = 0, a1 = 0, a2 = 360, ratio = 1, txtH = 2.5;
                    int flags = 0;
                    string txtVal = "";
                    List<double> polyX = new List<double>();
                    List<double> polyY = new List<double>();
                    List<double> polyBulge = new List<double>();
                    bool inOldPoly = false;

                    Action flushEntity = delegate()
                    {
                        if (string.IsNullOrEmpty(curType) || segs.Count + arcs.Count > 250000) return;
                        entityCount++;
                        if (curType == "LINE")
                        {
                            segs.Add(new DxfSeg { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Aci = curAci });
                        }
                        else if (curType == "LWPOLYLINE" && polyX.Count >= 2)
                        {
                            int n = polyX.Count;
                            bool closed = (flags & 1) != 0;
                            int lim = closed ? n : n - 1;
                            for (int k = 0; k < lim; k++)
                            {
                                int nk = (k + 1) % n;
                                double b = k < polyBulge.Count ? polyBulge[k] : 0;
                                if (Math.Abs(b) > 1e-4)
                                    AddBulgeArcSegments(segs, polyX[k], polyY[k], polyX[nk], polyY[nk], b, curAci);
                                else
                                    segs.Add(new DxfSeg { X1 = polyX[k], Y1 = polyY[k], X2 = polyX[nk], Y2 = polyY[nk], Aci = curAci });
                            }
                        }
                        else if (curType == "SPLINE" && polyX.Count >= 2)
                        {
                            for (int k = 0; k < polyX.Count - 1; k++)
                                segs.Add(new DxfSeg { X1 = polyX[k], Y1 = polyY[k], X2 = polyX[k + 1], Y2 = polyY[k + 1], Aci = curAci });
                        }
                        else if (curType == "CIRCLE" && rad > 1e-6)
                        {
                            arcs.Add(new DxfArc { Cx = x1, Cy = y1, R = rad, StartDeg = 0, EndDeg = 360, Aci = curAci });
                        }
                        else if (curType == "ARC" && rad > 1e-6)
                        {
                            arcs.Add(new DxfArc { Cx = x1, Cy = y1, R = rad, StartDeg = a1, EndDeg = a2, Aci = curAci });
                        }
                        else if (curType == "ELLIPSE")
                        {
                            double majLen = Math.Sqrt(x2 * x2 + y2 * y2);
                            if (majLen > 1e-6)
                            {
                                double rot = Math.Atan2(y2, x2);
                                double minLen = majLen * Math.Max(0.01, Math.Abs(ratio));
                                int steps = 48;
                                double t0 = a1, t1 = a2;
                                if (Math.Abs(t1 - t0) < 1e-4) { t0 = 0; t1 = Math.PI * 2.0; }
                                double px = 0, py = 0;
                                for (int s = 0; s <= steps; s++)
                                {
                                    double t = t0 + (t1 - t0) * s / steps;
                                    double lx = majLen * Math.Cos(t), ly = minLen * Math.Sin(t);
                                    double wx = x1 + lx * Math.Cos(rot) - ly * Math.Sin(rot);
                                    double wy = y1 + lx * Math.Sin(rot) + ly * Math.Cos(rot);
                                    if (s > 0) segs.Add(new DxfSeg { X1 = px, Y1 = py, X2 = wx, Y2 = wy, Aci = curAci });
                                    px = wx; py = wy;
                                }
                            }
                        }
                        else if (curType == "SOLID" || curType == "3DFACE")
                        {
                            segs.Add(new DxfSeg { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Aci = curAci });
                            segs.Add(new DxfSeg { X1 = x2, Y1 = y2, X2 = x3, Y2 = y3, Aci = curAci });
                            segs.Add(new DxfSeg { X1 = x3, Y1 = y3, X2 = x4, Y2 = y4, Aci = curAci });
                            segs.Add(new DxfSeg { X1 = x4, Y1 = y4, X2 = x1, Y2 = y1, Aci = curAci });
                        }
                        else if ((curType == "TEXT" || curType == "MTEXT") && !string.IsNullOrEmpty(txtVal) && txts.Count < 800)
                        {
                            string clean = Regex.Replace(txtVal, @"\\[A-Za-z][^;]*;|[{}]|\\P", " ").Trim();
                            if (clean.Length > 0) txts.Add(new DxfTxt { X = x1, Y = y1, H = txtH, Text = clean, Aci = curAci });
                        }
                    };

                    string codeLine;
                    while ((codeLine = sr.ReadLine()) != null)
                    {
                        string valLine = sr.ReadLine();
                        if (valLine == null) break;
                        int code;
                        if (!int.TryParse(codeLine.Trim(), out code)) continue;
                        string val = valLine.Trim();

                        if (code == 2 && val == "ENTITIES") { inEntities = true; continue; }
                        if (!inEntities) continue;
                        if (code == 0 && val == "ENDSEC") { flushEntity(); break; }

                        if (code == 0)
                        {
                            if (val == "VERTEX" && inOldPoly)
                            {
                                continue;
                            }
                            if (val == "SEQEND" && inOldPoly)
                            {
                                curType = "LWPOLYLINE";
                                flushEntity();
                                inOldPoly = false; curType = null;
                                polyX.Clear(); polyY.Clear(); polyBulge.Clear();
                                continue;
                            }
                            flushEntity();
                            curType = val;
                            curAci = 7; x1 = y1 = x2 = y2 = x3 = y3 = x4 = y4 = 0;
                            rad = 0; a1 = 0; a2 = 360; ratio = 1; txtH = 2.5; flags = 0; txtVal = "";
                            polyX.Clear(); polyY.Clear(); polyBulge.Clear();
                            inOldPoly = (val == "POLYLINE");
                            continue;
                        }

                        if (code == 62) { int c; if (int.TryParse(val, out c)) curAci = Math.Abs(c); }
                        else if (code == 70) { int f; if (int.TryParse(val, out f)) flags = f; }
                        else if (code == 10)
                        {
                            double v = ParseDbl(val);
                            if (curType == "LWPOLYLINE" || curType == "SPLINE" || inOldPoly) { polyX.Add(v); polyBulge.Add(0); }
                            else x1 = v;
                        }
                        else if (code == 20)
                        {
                            double v = ParseDbl(val);
                            if (curType == "LWPOLYLINE" || curType == "SPLINE" || inOldPoly) polyY.Add(v);
                            else y1 = v;
                        }
                        else if (code == 42 && (curType == "LWPOLYLINE" || inOldPoly) && polyBulge.Count > 0)
                            polyBulge[polyBulge.Count - 1] = ParseDbl(val);
                        else if (code == 11) x2 = ParseDbl(val);
                        else if (code == 21) y2 = ParseDbl(val);
                        else if (code == 12) x3 = ParseDbl(val);
                        else if (code == 22) y3 = ParseDbl(val);
                        else if (code == 13) x4 = ParseDbl(val);
                        else if (code == 23) y4 = ParseDbl(val);
                        else if (code == 40) { rad = ParseDbl(val); ratio = rad; txtH = rad; }
                        else if (code == 41 && curType == "ELLIPSE") a1 = ParseDbl(val);
                        else if (code == 42 && curType == "ELLIPSE") a2 = ParseDbl(val);
                        else if (code == 50) a1 = ParseDbl(val);
                        else if (code == 51) a2 = ParseDbl(val);
                        else if (code == 1 || code == 3) txtVal += val;
                    }
                }

                if (segs.Count == 0 && arcs.Count == 0) return null;

                double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
                foreach (DxfSeg s in segs)
                {
                    if (s.X1 < minX) minX = s.X1; if (s.X1 > maxX) maxX = s.X1;
                    if (s.X2 < minX) minX = s.X2; if (s.X2 > maxX) maxX = s.X2;
                    if (s.Y1 < minY) minY = s.Y1; if (s.Y1 > maxY) maxY = s.Y1;
                    if (s.Y2 < minY) minY = s.Y2; if (s.Y2 > maxY) maxY = s.Y2;
                }
                foreach (DxfArc a in arcs)
                {
                    if (a.Cx - a.R < minX) minX = a.Cx - a.R; if (a.Cx + a.R > maxX) maxX = a.Cx + a.R;
                    if (a.Cy - a.R < minY) minY = a.Cy - a.R; if (a.Cy + a.R > maxY) maxY = a.Cy + a.R;
                }
                double dw = Math.Max(1e-6, maxX - minX);
                double dh = Math.Max(1e-6, maxY - minY);
                metaNote = string.Format(CultureInfo.InvariantCulture, "AutoCAD DXF · {0} entities · {1:0.#}×{2:0.#}", entityCount, dw, dh);

                int targetW = Math.Max(1200, Math.Min(2000, maxDim > 0 ? maxDim : 1800));
                int targetH = (int)Math.Max(700, Math.Min(1600, Math.Round(targetW * (dh / dw))));
                if (targetH > targetW) { int t = targetW; targetW = Math.Max(900, (int)Math.Round(targetH * (dw / dh))); targetH = t; }
                const int pad = 56;
                double sc = Math.Min((targetW - pad * 2) / dw, (targetH - pad * 2) / dh);
                double ox = (targetW - dw * sc) * 0.5 - minX * sc;
                double oy = (targetH - dh * sc) * 0.5;

                // For full view (maxDim > 420), emit TRUE INFINITE-ZOOM VECTOR SVG (zero pixels at any zoom!)
                if (maxDim > 420 && (segs.Count + arcs.Count) <= 120000)
                {
                    mime = "image/svg+xml";
                    StringBuilder sb = new StringBuilder(Math.Min(4 * 1024 * 1024, (segs.Count + arcs.Count) * 72 + 1024));
                    CultureInfo inv = CultureInfo.InvariantCulture;
                    sb.AppendFormat(inv, "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{0}\" height=\"{1}\" viewBox=\"0 0 {0} {1}\">", targetW, targetH);
                    sb.AppendFormat(inv, "<rect width=\"{0}\" height=\"{1}\" fill=\"#13151A\"/>", targetW, targetH);
                    sb.Append("<g stroke=\"rgba(255,255,255,0.06)\" stroke-width=\"1\" vector-effect=\"non-scaling-stroke\">");
                    for (int gx = 60; gx < targetW; gx += 60)
                        sb.AppendFormat(inv, "<line x1=\"{0}\" y1=\"0\" x2=\"{0}\" y2=\"{1}\"/>", gx, targetH);
                    for (int gy = 60; gy < targetH; gy += 60)
                        sb.AppendFormat(inv, "<line x1=\"0\" y1=\"{0}\" x2=\"{1}\" y2=\"{0}\"/>", gy, targetW);
                    sb.Append("</g>");

                    // Group segments by ACI color for ultra-compact, razor-sharp SVG paths
                    Dictionary<int, StringBuilder> colorPaths = new Dictionary<int, StringBuilder>();
                    foreach (DxfSeg s in segs)
                    {
                        StringBuilder psb;
                        if (!colorPaths.TryGetValue(s.Aci, out psb))
                        {
                            psb = new StringBuilder();
                            colorPaths[s.Aci] = psb;
                        }
                        double px1 = s.X1 * sc + ox, py1 = targetH - oy - (s.Y1 - minY) * sc;
                        double px2 = s.X2 * sc + ox, py2 = targetH - oy - (s.Y2 - minY) * sc;
                        psb.AppendFormat(inv, "M{0:0.##} {1:0.##}L{2:0.##} {3:0.##}", px1, py1, px2, py2);
                    }
                    foreach (KeyValuePair<int, StringBuilder> kv in colorPaths)
                    {
                        System.Drawing.Color c = AciToColor(kv.Key);
                        sb.AppendFormat(inv, "<path d=\"{0}\" fill=\"none\" stroke=\"#{1:X2}{2:X2}{3:X2}\" stroke-width=\"1.4\" stroke-linecap=\"round\" vector-effect=\"non-scaling-stroke\"/>", kv.Value.ToString(), c.R, c.G, c.B);
                    }
                    foreach (DxfArc a in arcs)
                    {
                        double rr = a.R * sc;
                        if (rr < 0.25) continue;
                        double cx = a.Cx * sc + ox, cy = targetH - oy - (a.Cy - minY) * sc;
                        System.Drawing.Color c = AciToColor(a.Aci);
                        if (Math.Abs(a.EndDeg - a.StartDeg) >= 359.5)
                        {
                            sb.AppendFormat(inv, "<circle cx=\"{0:0.##}\" cy=\"{1:0.##}\" r=\"{2:0.##}\" fill=\"none\" stroke=\"#{3:X2}{4:X2}{5:X2}\" stroke-width=\"1.4\" vector-effect=\"non-scaling-stroke\"/>", cx, cy, rr, c.R, c.G, c.B);
                        }
                        else
                        {
                            double sweep = a.EndDeg - a.StartDeg;
                            while (sweep <= 0) sweep += 360.0;
                            double rad1 = a.StartDeg * Math.PI / 180.0;
                            double rad2 = (a.StartDeg + sweep) * Math.PI / 180.0;
                            double ax1 = cx + rr * Math.Cos(rad1), ay1 = cy - rr * Math.Sin(rad1);
                            double ax2 = cx + rr * Math.Cos(rad2), ay2 = cy - rr * Math.Sin(rad2);
                            int largeArc = sweep > 180.0 ? 1 : 0;
                            sb.AppendFormat(inv, "<path d=\"M{0:0.##} {1:0.##}A{2:0.##} {2:0.##} 0 {3} 0 {4:0.##} {5:0.##}\" fill=\"none\" stroke=\"#{6:X2}{7:X2}{8:X2}\" stroke-width=\"1.4\" stroke-linecap=\"round\" vector-effect=\"non-scaling-stroke\"/>", ax1, ay1, rr, largeArc, ax2, ay2, c.R, c.G, c.B);
                        }
                    }
                    foreach (DxfTxt t in txts)
                    {
                        double fsz = Math.Max(8.0, Math.Min(42.0, t.H * sc * 0.9));
                        double tx = t.X * sc + ox, ty = targetH - oy - (t.Y - minY) * sc;
                        System.Drawing.Color c = AciToColor(t.Aci);
                        string esc = t.Text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
                        sb.AppendFormat(inv, "<text x=\"{0:0.##}\" y=\"{1:0.##}\" fill=\"#{2:X2}{3:X2}{4:X2}\" font-family=\"Segoe UI,sans-serif\" font-size=\"{5:0.##}\">{6}</text>", tx, ty, c.R, c.G, c.B, fsz, esc);
                    }
                    sb.Append("</svg>");
                    return Encoding.UTF8.GetBytes(sb.ToString());
                }

                using (Bitmap bmp = new Bitmap(targetW, targetH, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.Clear(System.Drawing.Color.FromArgb(255, 19, 21, 26));

                    // Subtle CAD technical grid
                    using (System.Drawing.Pen gp = new System.Drawing.Pen(System.Drawing.Color.FromArgb(20, 255, 255, 255), 1f))
                    {
                        for (int gx = 0; gx < targetW; gx += 60) g.DrawLine(gp, gx, 0, gx, targetH);
                        for (int gy = 0; gy < targetH; gy += 60) g.DrawLine(gp, 0, gy, targetW, gy);
                    }

                    Dictionary<int, System.Drawing.Pen> penCache = new Dictionary<int, System.Drawing.Pen>();
                    Func<int, System.Drawing.Pen> getPen = delegate(int aci)
                    {
                        System.Drawing.Pen p;
                        if (!penCache.TryGetValue(aci, out p))
                        {
                            p = new System.Drawing.Pen(AciToColor(aci), 1.35f);
                            penCache[aci] = p;
                        }
                        return p;
                    };

                    try
                    {
                        foreach (DxfSeg s in segs)
                        {
                            float px1 = (float)(s.X1 * sc + ox), py1 = (float)(targetH - oy - (s.Y1 - minY) * sc);
                            float px2 = (float)(s.X2 * sc + ox), py2 = (float)(targetH - oy - (s.Y2 - minY) * sc);
                            g.DrawLine(getPen(s.Aci), px1, py1, px2, py2);
                        }
                        foreach (DxfArc a in arcs)
                        {
                            float rr = (float)(a.R * sc);
                            if (rr < 0.6f) continue;
                            float cx = (float)(a.Cx * sc + ox), cy = (float)(targetH - oy - (a.Cy - minY) * sc);
                            if (Math.Abs(a.EndDeg - a.StartDeg) >= 359.5)
                                g.DrawEllipse(getPen(a.Aci), cx - rr, cy - rr, rr * 2, rr * 2);
                            else
                            {
                                double sweep = a.EndDeg - a.StartDeg;
                                while (sweep <= 0) sweep += 360;
                                g.DrawArc(getPen(a.Aci), cx - rr, cy - rr, rr * 2, rr * 2, (float)(-a.StartDeg), (float)(-sweep));
                            }
                        }
                        foreach (DxfTxt t in txts)
                        {
                            float fsz = Math.Max(8f, Math.Min(36f, (float)(t.H * sc * 0.85)));
                            float tx = (float)(t.X * sc + ox), ty = (float)(targetH - oy - (t.Y - minY) * sc) - fsz;
                            using (Font f = new Font("Segoe UI", fsz, GraphicsUnit.Pixel))
                            using (SolidBrush br = new SolidBrush(AciToColor(t.Aci)))
                                g.DrawString(t.Text, f, br, tx, ty);
                        }
                    }
                    finally
                    {
                        foreach (System.Drawing.Pen p in penCache.Values) p.Dispose();
                    }

                    DrawCadHudLabel(g, targetW, targetH, metaNote);
                    using (MemoryStream ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); return ms.ToArray(); }
                }
            }
            catch { return null; }
        }

        private static void AddBulgeArcSegments(List<DxfSeg> segs, double x1, double y1, double x2, double y2, double bulge, int aci)
        {
            double dx = x2 - x1, dy = y2 - y1;
            double chord = Math.Sqrt(dx * dx + dy * dy);
            if (chord < 1e-6) return;
            double theta = 4.0 * Math.Atan(bulge);
            double r = chord / (2.0 * Math.Sin(Math.Abs(theta) / 2.0));
            double mx = (x1 + x2) * 0.5, my = (y1 + y2) * 0.5;
            double d = Math.Sqrt(Math.Max(0, r * r - (chord * 0.5) * (chord * 0.5)));
            double nx = -dy / chord, ny = dx / chord;
            double sign = (bulge > 0 ? 1.0 : -1.0) * (Math.Abs(theta) > Math.PI ? -1.0 : 1.0);
            double cx = mx + nx * d * sign, cy = my + ny * d * sign;
            double a0 = Math.Atan2(y1 - cy, x1 - cx);
            int steps = Math.Max(6, Math.Min(28, (int)Math.Ceiling(Math.Abs(theta) / 0.2)));
            double px = x1, py = y1;
            for (int i = 1; i <= steps; i++)
            {
                double a = a0 + theta * i / steps;
                double qx = cx + r * Math.Cos(a), qy = cy + r * Math.Sin(a);
                segs.Add(new DxfSeg { X1 = px, Y1 = py, X2 = qx, Y2 = qy, Aci = aci });
                px = qx; py = qy;
            }
        }

        private static System.Drawing.Color AciToColor(int aci)
        {
            switch (aci)
            {
                case 1: return System.Drawing.Color.FromArgb(255, 248, 113, 113); // Red
                case 2: return System.Drawing.Color.FromArgb(255, 250, 204, 21);  // Yellow
                case 3: return System.Drawing.Color.FromArgb(255, 74, 222, 128);  // Green
                case 4: return System.Drawing.Color.FromArgb(255, 34, 211, 238);  // Cyan
                case 5: return System.Drawing.Color.FromArgb(255, 96, 165, 250);  // Blue
                case 6: return System.Drawing.Color.FromArgb(255, 232, 121, 249); // Magenta
                case 8: return System.Drawing.Color.FromArgb(255, 148, 163, 184); // Gray
                case 9: return System.Drawing.Color.FromArgb(255, 203, 213, 225); // Light Gray
                case 30: return System.Drawing.Color.FromArgb(255, 252, 150, 31); // Nilly Orange
                default: return System.Drawing.Color.FromArgb(255, 236, 240, 246);
            }
        }

        // ====================================================================
        // 9. REAL 3D ISOMETRIC SHADED MESH RENDERER (.STL, .OBJ, .PLY, .3MF!)
        // ====================================================================
        private struct Tri3D
        {
            public float Ax, Ay, Az, Bx, By, Bz, Cx, Cy, Cz;
            public float Depth;
            public byte Shade;
        }

        private static byte[] TryDecode3DMesh(string filePath, string ext, int maxDim, out string metaNote)
        {
            metaNote = "3D Mesh";
            try
            {
                if (new FileInfo(filePath).Length > 100L * 1024L * 1024L) return null;
                List<Tri3D> tris = null;
                if (ext == ".stl") tris = ParseStl(filePath);
                else if (ext == ".obj") tris = ParseObj(filePath);
                else if (ext == ".ply") tris = ParsePly(filePath);
                if (tris == null || tris.Count == 0) return null;
                return RenderTrianglesIsometric(tris, ext.TrimStart('.').ToUpperInvariant(), maxDim, out metaNote);
            }
            catch { return null; }
        }

        private static List<Tri3D> ParseStl(string filePath)
        {
            using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                if (fs.Length < 84) return null;
                byte[] hdr = new byte[84];
                fs.Read(hdr, 0, 84);
                uint binCount = BitConverter.ToUInt32(hdr, 80);
                long expectedBin = 84L + (long)binCount * 50L;
                bool isBinary = (binCount > 0 && Math.Abs(expectedBin - fs.Length) <= 16);

                if (isBinary)
                {
                    int step = binCount > 120000 ? (int)Math.Ceiling(binCount / 120000.0) : 1;
                    List<Tri3D> list = new List<Tri3D>((int)(binCount / step) + 1);
                    byte[] rec = new byte[50];
                    for (uint i = 0; i < binCount; i++)
                    {
                        if (fs.Read(rec, 0, 50) < 50) break;
                        if (i % (uint)step != 0) continue;
                        list.Add(new Tri3D
                        {
                            Ax = BitConverter.ToSingle(rec, 12), Ay = BitConverter.ToSingle(rec, 16), Az = BitConverter.ToSingle(rec, 20),
                            Bx = BitConverter.ToSingle(rec, 24), By = BitConverter.ToSingle(rec, 28), Bz = BitConverter.ToSingle(rec, 32),
                            Cx = BitConverter.ToSingle(rec, 36), Cy = BitConverter.ToSingle(rec, 40), Cz = BitConverter.ToSingle(rec, 44)
                        });
                    }
                    return list;
                }
            }

            // ASCII STL
            List<Tri3D> ascii = new List<Tri3D>();
            using (StreamReader sr = new StreamReader(filePath, Encoding.ASCII))
            {
                float[] v = new float[9];
                int vi = 0;
                string line;
                while ((line = sr.ReadLine()) != null && ascii.Count < 150000)
                {
                    string t = line.Trim();
                    if (!t.StartsWith("vertex ", StringComparison.OrdinalIgnoreCase)) continue;
                    string[] p = t.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length < 4) continue;
                    v[vi++] = (float)ParseDbl(p[1]);
                    v[vi++] = (float)ParseDbl(p[2]);
                    v[vi++] = (float)ParseDbl(p[3]);
                    if (vi == 9)
                    {
                        ascii.Add(new Tri3D { Ax = v[0], Ay = v[1], Az = v[2], Bx = v[3], By = v[4], Bz = v[5], Cx = v[6], Cy = v[7], Cz = v[8] });
                        vi = 0;
                    }
                }
            }
            return ascii;
        }

        private static List<Tri3D> ParseObj(string filePath)
        {
            List<float> vx = new List<float>(), vy = new List<float>(), vz = new List<float>();
            List<Tri3D> tris = new List<Tri3D>();
            using (StreamReader sr = new StreamReader(filePath, Encoding.UTF8, true))
            {
                string line;
                while ((line = sr.ReadLine()) != null && tris.Count < 150000)
                {
                    string t = line.Trim();
                    if (t.StartsWith("v ", StringComparison.Ordinal))
                    {
                        string[] p = t.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        if (p.Length >= 4) { vx.Add((float)ParseDbl(p[1])); vy.Add((float)ParseDbl(p[2])); vz.Add((float)ParseDbl(p[3])); }
                    }
                    else if (t.StartsWith("f ", StringComparison.Ordinal))
                    {
                        string[] p = t.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        if (p.Length < 4) continue;
                        int[] idx = new int[p.Length - 1];
                        bool ok = true;
                        for (int k = 1; k < p.Length; k++)
                        {
                            string tok = p[k].Split('/')[0];
                            int raw;
                            if (!int.TryParse(tok, out raw)) { ok = false; break; }
                            int j = raw < 0 ? vx.Count + raw : raw - 1;
                            if (j < 0 || j >= vx.Count) { ok = false; break; }
                            idx[k - 1] = j;
                        }
                        if (!ok) continue;
                        for (int k = 1; k < idx.Length - 1; k++)
                        {
                            int a = idx[0], b = idx[k], c = idx[k + 1];
                            // OBJ is typically Y-up -> map (x, -z, y) to Z-up for uniform isometric studio view
                            tris.Add(new Tri3D
                            {
                                Ax = vx[a], Ay = -vz[a], Az = vy[a],
                                Bx = vx[b], By = -vz[b], Bz = vy[b],
                                Cx = vx[c], Cy = -vz[c], Cz = vy[c]
                            });
                        }
                    }
                }
            }
            return tris;
        }

        private static List<Tri3D> ParsePly(string filePath)
        {
            List<float> vx = new List<float>(), vy = new List<float>(), vz = new List<float>();
            List<Tri3D> tris = new List<Tri3D>();
            using (StreamReader sr = new StreamReader(filePath, Encoding.ASCII))
            {
                string line = sr.ReadLine();
                if (line == null || line.Trim() != "ply") return null;
                int vCount = 0, fCount = 0;
                bool isAscii = false;
                while ((line = sr.ReadLine()) != null)
                {
                    string t = line.Trim();
                    if (t.StartsWith("format ascii", StringComparison.OrdinalIgnoreCase)) isAscii = true;
                    else if (t.StartsWith("element vertex ", StringComparison.OrdinalIgnoreCase)) int.TryParse(t.Substring(15).Trim(), out vCount);
                    else if (t.StartsWith("element face ", StringComparison.OrdinalIgnoreCase)) int.TryParse(t.Substring(13).Trim(), out fCount);
                    else if (t == "end_header") break;
                }
                if (!isAscii || vCount <= 0 || vCount > 500000) return null;
                for (int i = 0; i < vCount; i++)
                {
                    line = sr.ReadLine(); if (line == null) break;
                    string[] p = line.Trim().Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length >= 3) { vx.Add((float)ParseDbl(p[0])); vy.Add((float)ParseDbl(p[1])); vz.Add((float)ParseDbl(p[2])); }
                }
                for (int i = 0; i < fCount && tris.Count < 150000; i++)
                {
                    line = sr.ReadLine(); if (line == null) break;
                    string[] p = line.Trim().Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length < 4) continue;
                    int cnt; if (!int.TryParse(p[0], out cnt) || cnt < 3 || p.Length < cnt + 1) continue;
                    int a = int.Parse(p[1]);
                    for (int k = 2; k < cnt; k++)
                    {
                        int b = int.Parse(p[k]), c = int.Parse(p[k + 1]);
                        if (a >= 0 && b >= 0 && c >= 0 && a < vx.Count && b < vx.Count && c < vx.Count)
                            tris.Add(new Tri3D { Ax = vx[a], Ay = vy[a], Az = vz[a], Bx = vx[b], By = vy[b], Bz = vz[b], Cx = vx[c], Cy = vy[c], Cz = vz[c] });
                    }
                }
            }
            return tris;
        }

        private static byte[] Render3mfModelXml(string xml, int maxDim, out string metaNote)
        {
            metaNote = "3MF 3D Model";
            List<float> vx = new List<float>(), vy = new List<float>(), vz = new List<float>();
            List<Tri3D> tris = new List<Tri3D>();
            foreach (Match m in Regex.Matches(xml, @"<vertex\s+[^>]*x=""([^""]+)""[^>]*y=""([^""]+)""[^>]*z=""([^""]+)"""))
            {
                vx.Add((float)ParseDbl(m.Groups[1].Value));
                vy.Add((float)ParseDbl(m.Groups[2].Value));
                vz.Add((float)ParseDbl(m.Groups[3].Value));
                if (vx.Count > 300000) break;
            }
            foreach (Match m in Regex.Matches(xml, @"<triangle\s+[^>]*v1=""(\d+)""[^>]*v2=""(\d+)""[^>]*v3=""(\d+)"""))
            {
                int a = int.Parse(m.Groups[1].Value), b = int.Parse(m.Groups[2].Value), c = int.Parse(m.Groups[3].Value);
                if (a < vx.Count && b < vx.Count && c < vx.Count)
                    tris.Add(new Tri3D { Ax = vx[a], Ay = vy[a], Az = vz[a], Bx = vx[b], By = vy[b], Bz = vz[b], Cx = vx[c], Cy = vy[c], Cz = vz[c] });
                if (tris.Count > 120000) break;
            }
            if (tris.Count == 0) return null;
            return RenderTrianglesIsometric(tris, "3MF", maxDim, out metaNote);
        }

        private static byte[] RenderTrianglesIsometric(List<Tri3D> tris, string label, int maxDim, out string metaNote)
        {
            float minX = float.MaxValue, minY = float.MaxValue, minZ = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue, maxZ = float.MinValue;
            for (int i = 0; i < tris.Count; i++)
            {
                Tri3D t = tris[i];
                if (t.Ax < minX) minX = t.Ax; if (t.Ax > maxX) maxX = t.Ax;
                if (t.Bx < minX) minX = t.Bx; if (t.Bx > maxX) maxX = t.Bx;
                if (t.Cx < minX) minX = t.Cx; if (t.Cx > maxX) maxX = t.Cx;
                if (t.Ay < minY) minY = t.Ay; if (t.Ay > maxY) maxY = t.Ay;
                if (t.By < minY) minY = t.By; if (t.By > maxY) maxY = t.By;
                if (t.Cy < minY) minY = t.Cy; if (t.Cy > maxY) maxY = t.Cy;
                if (t.Az < minZ) minZ = t.Az; if (t.Az > maxZ) maxZ = t.Az;
                if (t.Bz < minZ) minZ = t.Bz; if (t.Bz > maxZ) maxZ = t.Bz;
                if (t.Cz < minZ) minZ = t.Cz; if (t.Cz > maxZ) maxZ = t.Cz;
            }
            float cx = (minX + maxX) * 0.5f, cy = (minY + maxY) * 0.5f, cz = (minZ + maxZ) * 0.5f;
            float sx = maxX - minX, sy = maxY - minY, sz = maxZ - minZ;
            metaNote = string.Format(CultureInfo.InvariantCulture, "{0} 3D · {1:N0} tris · {2:0.#}×{3:0.#}×{4:0.#}", label, tris.Count, sx, sy, sz);

            // Isometric studio rotation (yaw 38°, pitch 28°)
            const float yaw = 0.6632f, pitch = 0.4887f;
            float cosY = (float)Math.Cos(yaw), sinY = (float)Math.Sin(yaw);
            float cosP = (float)Math.Cos(pitch), sinP = (float)Math.Sin(pitch);
            // Key light normalized vector
            const float lx = 0.48f, ly = -0.58f, lz = 0.66f;

            float pMinX = float.MaxValue, pMaxX = float.MinValue, pMinY = float.MaxValue, pMaxY = float.MinValue;
            Tri3D[] proj = new Tri3D[tris.Count];
            for (int i = 0; i < tris.Count; i++)
            {
                Tri3D s = tris[i];
                // World normal for studio lighting
                float ux = s.Bx - s.Ax, uy = s.By - s.Ay, uz = s.Bz - s.Az;
                float vx = s.Cx - s.Ax, vy = s.Cy - s.Ay, vz = s.Cz - s.Az;
                float nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
                float nl = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
                float ndl = nl > 1e-7f ? Math.Abs((nx * lx + ny * ly + nz * lz) / nl) : 0.5f;
                byte shade = (byte)Math.Max(46, Math.Min(245, (int)(52 + ndl * 188)));

                float ax = s.Ax - cx, ay = s.Ay - cy, az = s.Az - cz;
                float bx = s.Bx - cx, by = s.By - cy, bz = s.Bz - cz;
                float dx = s.Cx - cx, dy = s.Cy - cy, dz = s.Cz - cz;

                float pax = ax * cosY - ay * sinY, pay0 = ax * sinY + ay * cosY;
                float pay = pay0 * sinP - az * cosP, paz = pay0 * cosP + az * sinP;
                float pbx = bx * cosY - by * sinY, pby0 = bx * sinY + by * cosY;
                float pby = pby0 * sinP - bz * cosP, pbz = pby0 * cosP + bz * sinP;
                float pcx = dx * cosY - dy * sinY, pcy0 = dx * sinY + dy * cosY;
                float pcy = pcy0 * sinP - dz * cosP, pcz = pcy0 * cosP + dz * sinP;

                if (pax < pMinX) pMinX = pax; if (pax > pMaxX) pMaxX = pax;
                if (pbx < pMinX) pMinX = pbx; if (pbx > pMaxX) pMaxX = pbx;
                if (pcx < pMinX) pMinX = pcx; if (pcx > pMaxX) pMaxX = pcx;
                if (pay < pMinY) pMinY = pay; if (pay > pMaxY) pMaxY = pay;
                if (pby < pMinY) pMinY = pby; if (pby > pMaxY) pMaxY = pby;
                if (pcy < pMinY) pMinY = pcy; if (pcy > pMaxY) pMaxY = pcy;

                proj[i] = new Tri3D { Ax = pax, Ay = pay, Bx = pbx, By = pby, Cx = pcx, Cy = pcy, Depth = (paz + pbz + pcz) / 3f, Shade = shade };
            }

            Array.Sort(proj, delegate(Tri3D a, Tri3D b) { return a.Depth.CompareTo(b.Depth); });

            int W = Math.Max(1000, Math.Min(1600, maxDim > 0 ? maxDim : 1400));
            int H = (int)(W * 0.72);
            float spanX = Math.Max(1e-5f, pMaxX - pMinX), spanY = Math.Max(1e-5f, pMaxY - pMinY);
            float scale = Math.Min((W - 140f) / spanX, (H - 140f) / spanY);
            float ox = (W - spanX * scale) * 0.5f - pMinX * scale;
            float oy = (H - spanY * scale) * 0.5f - pMinY * scale;

            using (Bitmap bmp = new Bitmap(W, H, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(System.Drawing.Color.FromArgb(255, 20, 22, 27));

                // Subtle studio radial vignette / floor lines
                using (System.Drawing.Pen gp = new System.Drawing.Pen(System.Drawing.Color.FromArgb(16, 255, 255, 255), 1f))
                {
                    for (int gx = 0; gx < W; gx += 64) g.DrawLine(gp, gx, 0, gx, H);
                    for (int gy = 0; gy < H; gy += 64) g.DrawLine(gp, 0, gy, W, gy);
                }

                PointF[] pts = new PointF[3];
                bool drawEdges = proj.Length <= 8000;
                using (System.Drawing.Pen edgePen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(42, 16, 18, 22), 0.7f))
                {
                    for (int i = 0; i < proj.Length; i++)
                    {
                        Tri3D t = proj[i];
                        pts[0] = new PointF(t.Ax * scale + ox, t.Ay * scale + oy);
                        pts[1] = new PointF(t.Bx * scale + ox, t.By * scale + oy);
                        pts[2] = new PointF(t.Cx * scale + ox, t.Cy * scale + oy);
                        // Warm metallic studio clay shading
                        byte r = (byte)Math.Min(255, (int)(t.Shade * 0.98f + 10));
                        byte gr = (byte)Math.Min(255, (int)(t.Shade * 0.96f + 6));
                        byte b = (byte)Math.Min(255, (int)(t.Shade * 0.92f + 2));
                        using (SolidBrush br = new SolidBrush(System.Drawing.Color.FromArgb(255, r, gr, b)))
                            g.FillPolygon(br, pts);
                        if (drawEdges) g.DrawPolygon(edgePen, pts);
                    }
                }

                DrawCadHudLabel(g, W, H, metaNote);
                using (MemoryStream ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); return ms.ToArray(); }
            }
        }

        // ====================================================================
        // 10. STEP / IGES / IFC WIREFRAME & POINT-CLOUD CAD RENDERER
        // ====================================================================
        private static byte[] TryDecodeStepIgesIfc(string filePath, string ext, int maxDim, out string metaNote)
        {
            metaNote = ext.TrimStart('.').ToUpperInvariant() + " CAD";
            try
            {
                if (new FileInfo(filePath).Length > 60L * 1024L * 1024L) return null;
                List<float[]> pts3 = new List<float[]>();
                List<int[]> edges = new List<int[]>();
                string title = "";

                if (ext == ".step" || ext == ".stp" || ext == ".ifc")
                {
                    Dictionary<int, int> idToIdx = new Dictionary<int, int>();
                    using (StreamReader sr = new StreamReader(filePath, Encoding.UTF8, true))
                    {
                        string line;
                        int lines = 0;
                        while ((line = sr.ReadLine()) != null && lines++ < 350000 && pts3.Count < 80000)
                        {
                            if (title.Length == 0 && (line.IndexOf("PRODUCT(", StringComparison.OrdinalIgnoreCase) >= 0 || line.IndexOf("IFCPROJECT(", StringComparison.OrdinalIgnoreCase) >= 0))
                            {
                                Match tm = Regex.Match(line, @"'([^']{2,48})'");
                                if (tm.Success) title = tm.Groups[1].Value;
                            }
                            if (line.IndexOf("CARTESIAN_POINT", StringComparison.OrdinalIgnoreCase) >= 0 || line.IndexOf("IFCCARTESIANPOINT", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                Match m = Regex.Match(line, @"#(\d+)\s*=[^(]*\([^()]*\(\s*([-+]?\d*\.?\d+(?:[eE][-+]?\d+)?)\s*,\s*([-+]?\d*\.?\d+(?:[eE][-+]?\d+)?)(?:\s*,\s*([-+]?\d*\.?\d+(?:[eE][-+]?\d+)?))?\s*\)");
                                if (m.Success)
                                {
                                    int eid = int.Parse(m.Groups[1].Value);
                                    float x = (float)ParseDbl(m.Groups[2].Value);
                                    float y = (float)ParseDbl(m.Groups[3].Value);
                                    float z = m.Groups[4].Success ? (float)ParseDbl(m.Groups[4].Value) : 0f;
                                    idToIdx[eid] = pts3.Count;
                                    pts3.Add(new float[] { x, y, z });
                                }
                            }
                            else if (line.IndexOf("POLYLINE", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                MatchCollection refs = Regex.Matches(line, @"#(\d+)");
                                int prev = -1;
                                for (int k = 1; k < refs.Count; k++)
                                {
                                    int r = int.Parse(refs[k].Groups[1].Value);
                                    int idx;
                                    if (idToIdx.TryGetValue(r, out idx))
                                    {
                                        if (prev >= 0) edges.Add(new int[] { prev, idx });
                                        prev = idx;
                                    }
                                }
                            }
                        }
                    }
                }
                else if (ext == ".iges" || ext == ".igs")
                {
                    using (StreamReader sr = new StreamReader(filePath, Encoding.ASCII))
                    {
                        StringBuilder pbuf = new StringBuilder();
                        string line;
                        int lines = 0;
                        while ((line = sr.ReadLine()) != null && lines++ < 250000 && edges.Count < 80000)
                        {
                            if (line.Length < 73 || line[72] != 'P') continue;
                            string part = line.Substring(0, Math.Min(64, line.Length)).Trim();
                            pbuf.Append(part);
                            if (part.EndsWith(";"))
                            {
                                string rec = pbuf.ToString().TrimEnd(';');
                                pbuf.Length = 0;
                                if (rec.StartsWith("110,", StringComparison.Ordinal))
                                {
                                    string[] tok = rec.Split(',');
                                    if (tok.Length >= 7)
                                    {
                                        int i0 = pts3.Count;
                                        pts3.Add(new float[] { (float)ParseDbl(tok[1]), (float)ParseDbl(tok[2]), (float)ParseDbl(tok[3]) });
                                        pts3.Add(new float[] { (float)ParseDbl(tok[4]), (float)ParseDbl(tok[5]), (float)ParseDbl(tok[6]) });
                                        edges.Add(new int[] { i0, i0 + 1 });
                                    }
                                }
                            }
                        }
                    }
                }

                if (pts3.Count < 2) return null;

                float minX = float.MaxValue, minY = float.MaxValue, minZ = float.MaxValue;
                float maxX = float.MinValue, maxY = float.MinValue, maxZ = float.MinValue;
                foreach (float[] p in pts3)
                {
                    if (p[0] < minX) minX = p[0]; if (p[0] > maxX) maxX = p[0];
                    if (p[1] < minY) minY = p[1]; if (p[1] > maxY) maxY = p[1];
                    if (p[2] < minZ) minZ = p[2]; if (p[2] > maxZ) maxZ = p[2];
                }
                float cx = (minX + maxX) * 0.5f, cy = (minY + maxY) * 0.5f, cz = (minZ + maxZ) * 0.5f;
                metaNote = string.Format(CultureInfo.InvariantCulture, "{0}{1} · {2:0.#}×{3:0.#}×{4:0.#}",
                    ext.TrimStart('.').ToUpperInvariant(),
                    title.Length > 0 ? " (" + title + ")" : "",
                    maxX - minX, maxY - minY, maxZ - minZ);

                const float yaw = 0.6632f, pitch = 0.4887f;
                float cosY = (float)Math.Cos(yaw), sinY = (float)Math.Sin(yaw);
                float cosP = (float)Math.Cos(pitch), sinP = (float)Math.Sin(pitch);

                PointF[] p2 = new PointF[pts3.Count];
                float pMinX = float.MaxValue, pMaxX = float.MinValue, pMinY = float.MaxValue, pMaxY = float.MinValue;
                for (int i = 0; i < pts3.Count; i++)
                {
                    float ax = pts3[i][0] - cx, ay = pts3[i][1] - cy, az = pts3[i][2] - cz;
                    float px = ax * cosY - ay * sinY;
                    float py = (ax * sinY + ay * cosY) * sinP - az * cosP;
                    p2[i] = new PointF(px, py);
                    if (px < pMinX) pMinX = px; if (px > pMaxX) pMaxX = px;
                    if (py < pMinY) pMinY = py; if (py > pMaxY) pMaxY = py;
                }

                int W = Math.Max(1000, Math.Min(1600, maxDim > 0 ? maxDim : 1400));
                int H = (int)(W * 0.72);
                float scale = Math.Min((W - 140f) / Math.Max(1e-5f, pMaxX - pMinX), (H - 140f) / Math.Max(1e-5f, pMaxY - pMinY));
                float ox = (W - (pMaxX - pMinX) * scale) * 0.5f - pMinX * scale;
                float oy = (H - (pMaxY - pMinY) * scale) * 0.5f - pMinY * scale;

                using (Bitmap bmp = new Bitmap(W, H, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.Clear(System.Drawing.Color.FromArgb(255, 19, 21, 26));
                    using (System.Drawing.Pen gp = new System.Drawing.Pen(System.Drawing.Color.FromArgb(18, 255, 255, 255), 1f))
                    {
                        for (int gx = 0; gx < W; gx += 60) g.DrawLine(gp, gx, 0, gx, H);
                        for (int gy = 0; gy < H; gy += 60) g.DrawLine(gp, 0, gy, W, gy);
                    }
                    // Draw wireframe bounding box
                    float[,] bc = new float[,] {
                        {minX-cx,minY-cy,minZ-cz},{maxX-cx,minY-cy,minZ-cz},{maxX-cx,maxY-cy,minZ-cz},{minX-cx,maxY-cy,minZ-cz},
                        {minX-cx,minY-cy,maxZ-cz},{maxX-cx,minY-cy,maxZ-cz},{maxX-cx,maxY-cy,maxZ-cz},{minX-cx,maxY-cy,maxZ-cz}
                    };
                    PointF[] bp = new PointF[8];
                    for (int k = 0; k < 8; k++)
                    {
                        float px = bc[k, 0] * cosY - bc[k, 1] * sinY;
                        float py = (bc[k, 0] * sinY + bc[k, 1] * cosY) * sinP - bc[k, 2] * cosP;
                        bp[k] = new PointF(px * scale + ox, py * scale + oy);
                    }
                    int[,] be = new int[,] { {0,1},{1,2},{2,3},{3,0},{4,5},{5,6},{6,7},{7,4},{0,4},{1,5},{2,6},{3,7} };
                    using (System.Drawing.Pen boxPen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(65, 252, 150, 31), 1f))
                    {
                        boxPen.DashStyle = System.Drawing.Drawing2D.DashStyle.Dash;
                        for (int k = 0; k < 12; k++) g.DrawLine(boxPen, bp[be[k, 0]], bp[be[k, 1]]);
                    }

                    if (edges.Count > 0)
                    {
                        using (System.Drawing.Pen ep = new System.Drawing.Pen(System.Drawing.Color.FromArgb(225, 232, 238, 246), 1.35f))
                        {
                            foreach (int[] e in edges)
                            {
                                PointF a = p2[e[0]], b = p2[e[1]];
                                g.DrawLine(ep, a.X * scale + ox, a.Y * scale + oy, b.X * scale + ox, b.Y * scale + oy);
                            }
                        }
                    }
                    else
                    {
                        // Connect sequential CAD curve points + plot vertices cleanly
                        using (System.Drawing.Pen ep = new System.Drawing.Pen(System.Drawing.Color.FromArgb(140, 220, 230, 242), 1.1f))
                        using (SolidBrush br = new SolidBrush(System.Drawing.Color.FromArgb(230, 252, 150, 31)))
                        {
                            int step = pts3.Count > 12000 ? pts3.Count / 12000 : 1;
                            for (int i = 0; i < p2.Length; i += step)
                            {
                                float x = p2[i].X * scale + ox, y = p2[i].Y * scale + oy;
                                if (i > 0 && step == 1)
                                {
                                    float px = p2[i - 1].X * scale + ox, py = p2[i - 1].Y * scale + oy;
                                    if ((x - px) * (x - px) + (y - py) * (y - py) < 18000) g.DrawLine(ep, px, py, x, y);
                                }
                                g.FillRectangle(br, x - 1.5f, y - 1.5f, 3f, 3f);
                            }
                        }
                    }

                    DrawCadHudLabel(g, W, H, metaNote);
                    using (MemoryStream ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); return ms.ToArray(); }
                }
            }
            catch { return null; }
        }

        // ====================================================================
        // 11. EMBEDDED PNG / JPEG SCANNER (Affinity, Revit, SketchUp, Rhino, SolidWorks, ArchiCAD, 3ds Max...)
        // ====================================================================
        private static byte[] TryExtractEmbeddedPng(string filePath)
        {
            try
            {
                long fLen = new FileInfo(filePath).Length;
                List<long> windows = BuildScanWindows(fLen);
                byte[] best = null;

                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    for (int w = 0; w < windows.Count; w += 2)
                    {
                        long start = windows[w], len = windows[w + 1];
                        byte[] buf = new byte[(int)len];
                        fs.Seek(start, SeekOrigin.Begin);
                        int n = fs.Read(buf, 0, buf.Length);
                        int idx = 0;
                        while (idx < n - 33)
                        {
                            int pos = IndexOfBytes(buf, PngSig, idx, n);
                            if (pos < 0) break;
                            byte[] png = ExtractValidPngAt(buf, pos, n);
                            if (png != null && (best == null || png.Length > best.Length)) best = png;
                            idx = pos + (png != null ? png.Length : 8);
                        }
                    }
                }
                return best;
            }
            catch { return null; }
        }

        private static byte[] TryExtractEmbeddedRaster(string filePath, out string mime)
        {
            mime = "image/png";
            byte[] bestPng = TryExtractEmbeddedPng(filePath);
            if (bestPng != null && bestPng.Length > 200) { mime = "image/png"; return bestPng; }

            try
            {
                long fLen = new FileInfo(filePath).Length;
                List<long> windows = BuildScanWindows(fLen);
                byte[] bestJpg = null;

                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    for (int w = 0; w < windows.Count; w += 2)
                    {
                        long start = windows[w], len = windows[w + 1];
                        byte[] buf = new byte[(int)len];
                        fs.Seek(start, SeekOrigin.Begin);
                        int n = fs.Read(buf, 0, buf.Length);
                        int idx = 0;
                        while (idx < n - 64)
                        {
                            if (buf[idx] == 0xFF && buf[idx + 1] == 0xD8 && buf[idx + 2] == 0xFF &&
                                (buf[idx + 3] == 0xE0 || buf[idx + 3] == 0xE1 || buf[idx + 3] == 0xDB || buf[idx + 3] == 0xEE))
                            {
                                int end = FindJpegEnd(buf, idx + 2, n);
                                if (end > idx + 500 && end - idx <= 12 * 1024 * 1024)
                                {
                                    int jLen = end - idx;
                                    if (bestJpg == null || jLen > bestJpg.Length)
                                    {
                                        byte[] cand = new byte[jLen];
                                        Buffer.BlockCopy(buf, idx, cand, 0, jLen);
                                        if (IsValidDecodableImage(cand)) bestJpg = cand;
                                    }
                                    idx = end;
                                    continue;
                                }
                            }
                            idx++;
                        }
                    }
                }
                if (bestJpg != null) { mime = "image/jpeg"; return bestJpg; }
            }
            catch { }
            return null;
        }

        private static List<long> BuildScanWindows(long fLen)
        {
            List<long> w = new List<long>();
            const long MaxChunk = 16L * 1024L * 1024L;
            if (fLen <= MaxChunk * 2)
            {
                w.Add(0); w.Add(Math.Min(fLen, MaxChunk * 2));
            }
            else
            {
                w.Add(0); w.Add(MaxChunk);
                w.Add(fLen - MaxChunk); w.Add(MaxChunk);
            }
            return w;
        }

        private static byte[] ExtractValidPngAt(byte[] buf, int start, int limit)
        {
            try
            {
                if (start + 33 > limit) return null;
                // First chunk must be IHDR (length 13)
                int ihdrLen = (buf[start + 8] << 24) | (buf[start + 9] << 16) | (buf[start + 10] << 8) | buf[start + 11];
                if (ihdrLen != 13 || buf[start + 12] != 'I' || buf[start + 13] != 'H' || buf[start + 14] != 'D' || buf[start + 15] != 'R')
                    return null;
                int pw = (buf[start + 16] << 24) | (buf[start + 17] << 16) | (buf[start + 18] << 8) | buf[start + 19];
                int ph = (buf[start + 20] << 24) | (buf[start + 21] << 16) | (buf[start + 22] << 8) | buf[start + 23];
                if (pw < 32 || ph < 32 || pw > 8192 || ph > 8192) return null;

                int pos = start + 8;
                while (pos + 12 <= limit)
                {
                    uint cLen = ((uint)buf[pos] << 24) | ((uint)buf[pos + 1] << 16) | ((uint)buf[pos + 2] << 8) | buf[pos + 3];
                    if (cLen > 16U * 1024U * 1024U) return null;
                    bool isEnd = (buf[pos + 4] == 'I' && buf[pos + 5] == 'E' && buf[pos + 6] == 'N' && buf[pos + 7] == 'D');
                    long next = (long)pos + 12L + cLen;
                    if (next > limit || next - start > 16L * 1024L * 1024L) return null;
                    pos = (int)next;
                    if (isEnd)
                    {
                        byte[] outPng = new byte[pos - start];
                        Buffer.BlockCopy(buf, start, outPng, 0, outPng.Length);
                        return outPng;
                    }
                }
            }
            catch { }
            return null;
        }

        private static int FindJpegEnd(byte[] buf, int pos, int limit)
        {
            while (pos + 4 < limit)
            {
                if (buf[pos] != 0xFF) { pos++; continue; }
                while (pos < limit && buf[pos] == 0xFF) pos++;
                if (pos >= limit) return -1;
                byte marker = buf[pos++];
                if (marker == 0xD9) return pos; // EOI
                if (marker == 0xDA)
                {
                    // SOS entropy-coded data — scan forward to unescaped FF D9
                    while (pos + 1 < limit)
                    {
                        if (buf[pos] == 0xFF && buf[pos + 1] == 0xD9) return pos + 2;
                        pos++;
                    }
                    return -1;
                }
                if (marker == 0x00 || marker == 0x01 || (marker >= 0xD0 && marker <= 0xD8)) continue;
                if (pos + 2 > limit) return -1;
                int segLen = (buf[pos] << 8) | buf[pos + 1];
                if (segLen < 2 || pos + segLen > limit) return -1;
                pos += segLen;
            }
            return -1;
        }

        private static bool IsValidDecodableImage(byte[] data)
        {
            try
            {
                using (MemoryStream ms = new MemoryStream(data))
                {
                    BitmapDecoder dec = BitmapDecoder.Create(ms, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                    return dec != null && dec.Frames.Count > 0 && dec.Frames[0].PixelWidth >= 32 && dec.Frames[0].PixelHeight >= 32;
                }
            }
            catch { return false; }
        }

        // ====================================================================
        // 12. BLENDER (.BLEND), METAFILE (.WMF/.EMF) & RADIANCE (.HDR)
        // ====================================================================
        private static byte[] TryDecodeBlendThumbnail(string filePath, out string metaNote)
        {
            metaNote = "Blender 3D";
            try
            {
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    byte[] m = new byte[2];
                    if (fs.Read(m, 0, 2) < 2) return null;
                    fs.Seek(0, SeekOrigin.Begin);
                    Stream src = (m[0] == 0x1F && m[1] == 0x8B) ? (Stream)new GZipStream(fs, CompressionMode.Decompress) : fs;
                    using (BinaryReader br = new BinaryReader(src))
                    {
                        byte[] hdr = br.ReadBytes(12);
                        if (hdr.Length < 12 || Encoding.ASCII.GetString(hdr, 0, 7) != "BLENDER") return null;
                        int ptrSize = hdr[7] == '-' ? 8 : 4;
                        bool be = hdr[8] == 'V';
                        metaNote = "Blender " + Encoding.ASCII.GetString(hdr, 9, 3);
                        int blockHdrSize = 4 + 4 + ptrSize + 4 + 4;

                        for (int b = 0; b < 64; b++)
                        {
                            byte[] bh = br.ReadBytes(blockHdrSize);
                            if (bh.Length < blockHdrSize) break;
                            string code = Encoding.ASCII.GetString(bh, 0, 4);
                            int sz = be ? ((bh[4] << 24) | (bh[5] << 16) | (bh[6] << 8) | bh[7]) : BitConverter.ToInt32(bh, 4);
                            if (sz < 0 || sz > 16 * 1024 * 1024) break;
                            if (code == "TEST" && sz > 16)
                            {
                                byte[] data = br.ReadBytes(sz);
                                int w = BitConverter.ToInt32(data, 0);
                                int h = BitConverter.ToInt32(data, 4);
                                if (w >= 32 && h >= 32 && w <= 2048 && h <= 2048 && data.Length >= 8 + w * h * 4)
                                {
                                    byte[] bgra = new byte[w * h * 4];
                                    for (int y = 0; y < h; y++)
                                    {
                                        int srcRow = 8 + (h - 1 - y) * w * 4;
                                        int dstRow = y * w * 4;
                                        for (int x = 0; x < w; x++)
                                        {
                                            bgra[dstRow + x * 4] = data[srcRow + x * 4 + 2];
                                            bgra[dstRow + x * 4 + 1] = data[srcRow + x * 4 + 1];
                                            bgra[dstRow + x * 4 + 2] = data[srcRow + x * 4];
                                            bgra[dstRow + x * 4 + 3] = data[srcRow + x * 4 + 3];
                                        }
                                    }
                                    return EncodeBgraToPng(bgra, w, h);
                                }
                                return null;
                            }
                            if (code == "ENDB") break;
                            br.ReadBytes(sz);
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private static byte[] TryDecodeMetafile(string filePath, int maxDim)
        {
            try
            {
                return RenderMetafileBytesToPng(File.ReadAllBytes(filePath), maxDim);
            }
            catch { return null; }
        }

        private static byte[] RenderMetafileBytesToPng(byte[] raw, int maxDim)
        {
            try
            {
                using (MemoryStream ms = new MemoryStream(raw))
                using (Metafile mf = new Metafile(ms))
                {
                    int w = Math.Max(1, mf.Width), h = Math.Max(1, mf.Height);
                    int target = Math.Max(600, Math.Min(1800, maxDim > 0 ? maxDim : 1600));
                    double sc = Math.Min((double)target / w, (double)target / h);
                    int ow = Math.Max(64, (int)Math.Round(w * sc));
                    int oh = Math.Max(64, (int)Math.Round(h * sc));
                    using (Bitmap bmp = new Bitmap(ow, oh, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = SmoothingMode.HighQuality;
                        g.Clear(System.Drawing.Color.White);
                        g.DrawImage(mf, 0, 0, ow, oh);
                        using (MemoryStream outMs = new MemoryStream()) { bmp.Save(outMs, ImageFormat.Png); return outMs.ToArray(); }
                    }
                }
            }
            catch { return null; }
        }

        private static byte[] TryDecodeRadianceHdr(string filePath, out string metaNote)
        {
            metaNote = "Radiance HDR";
            try
            {
                if (new FileInfo(filePath).Length > 64L * 1024L * 1024L) return null;
                byte[] d = File.ReadAllBytes(filePath);
                int pos = 0;
                // Read header until empty line
                while (pos < d.Length)
                {
                    int nl = Array.IndexOf<byte>(d, 10, pos);
                    if (nl < 0) return null;
                    string line = Encoding.ASCII.GetString(d, pos, nl - pos).Trim();
                    pos = nl + 1;
                    if (line.Length == 0) break;
                }
                int nl2 = Array.IndexOf<byte>(d, 10, pos);
                if (nl2 < 0) return null;
                string dimLine = Encoding.ASCII.GetString(d, pos, nl2 - pos).Trim();
                pos = nl2 + 1;
                Match dm = Regex.Match(dimLine, @"-Y\s+(\d+)\s+\+X\s+(\d+)");
                if (!dm.Success) return null;
                int h = int.Parse(dm.Groups[1].Value), w = int.Parse(dm.Groups[2].Value);
                if (w <= 0 || h <= 0 || w > 8192 || h > 8192) return null;
                metaNote = string.Format(CultureInfo.InvariantCulture, "Radiance HDR · {0}×{1}", w, h);

                byte[] bgra = new byte[w * h * 4];
                byte[] scan = new byte[w * 4];
                for (int y = 0; y < h; y++)
                {
                    if (pos + 4 <= d.Length && d[pos] == 2 && d[pos + 1] == 2 && ((d[pos + 2] << 8) | d[pos + 3]) == w)
                    {
                        pos += 4;
                        for (int ch = 0; ch < 4; ch++)
                        {
                            int x = 0;
                            while (x < w && pos < d.Length)
                            {
                                byte code = d[pos++];
                                if (code > 128)
                                {
                                    int cnt = code - 128;
                                    byte val = pos < d.Length ? d[pos++] : (byte)0;
                                    for (int k = 0; k < cnt && x < w; k++, x++) scan[x * 4 + ch] = val;
                                }
                                else
                                {
                                    for (int k = 0; k < code && x < w && pos < d.Length; k++, x++) scan[x * 4 + ch] = d[pos++];
                                }
                            }
                        }
                    }
                    else
                    {
                        if (pos + w * 4 > d.Length) break;
                        Buffer.BlockCopy(d, pos, scan, 0, w * 4);
                        pos += w * 4;
                    }
                    for (int x = 0; x < w; x++)
                    {
                        byte e = scan[x * 4 + 3];
                        int o = (y * w + x) * 4;
                        if (e == 0) { bgra[o] = bgra[o + 1] = bgra[o + 2] = 0; bgra[o + 3] = 255; continue; }
                        double f = Math.Pow(2.0, e - 136);
                        double r = scan[x * 4] * f, gr = scan[x * 4 + 1] * f, b = scan[x * 4 + 2] * f;
                        bgra[o + 2] = ClampByte(Math.Pow(r / (1.0 + r), 1.0 / 2.2) * 255.0);
                        bgra[o + 1] = ClampByte(Math.Pow(gr / (1.0 + gr), 1.0 / 2.2) * 255.0);
                        bgra[o] = ClampByte(Math.Pow(b / (1.0 + b), 1.0 / 2.2) * 255.0);
                        bgra[o + 3] = 255;
                    }
                }
                return EncodeBgraToPng(bgra, w, h);
            }
            catch { return null; }
        }

        // ====================================================================
        // SHARED BINARY, DIB, PNG & HUD HELPERS
        // ====================================================================
        private static void DrawCadHudLabel(Graphics g, int w, int h, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            using (Font f = new Font("Consolas", 12f, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                SizeF sz = g.MeasureString(text, f);
                RectangleF rect = new RectangleF(16, h - sz.Height - 20, sz.Width + 16, sz.Height + 8);
                using (SolidBrush bg = new SolidBrush(System.Drawing.Color.FromArgb(195, 16, 18, 22)))
                using (System.Drawing.Pen bd = new System.Drawing.Pen(System.Drawing.Color.FromArgb(60, 255, 255, 255), 1f))
                using (SolidBrush fg = new SolidBrush(System.Drawing.Color.FromArgb(220, 226, 232, 240)))
                {
                    g.FillRectangle(bg, rect);
                    g.DrawRectangle(bd, rect.X, rect.Y, rect.Width, rect.Height);
                    g.DrawString(text, f, fg, rect.X + 8, rect.Y + 4);
                }
            }
        }

        private static byte[] DibToPng(byte[] dib)
        {
            if (dib == null || dib.Length < 40) return null;
            try
            {
                uint hdrSz = BitConverter.ToUInt32(dib, 0);
                if (hdrSz < 40 || hdrSz > 124) return null;
                ushort bpp = BitConverter.ToUInt16(dib, 14);
                uint colorsUsed = BitConverter.ToUInt32(dib, 32);
                int palSize = (bpp <= 8) ? (int)((colorsUsed > 0 ? colorsUsed : (1U << bpp)) * 4U) : 0;
                uint pixelOff = 14U + hdrSz + (uint)palSize;
                byte[] bmp = new byte[14 + dib.Length];
                bmp[0] = (byte)'B'; bmp[1] = (byte)'M';
                Buffer.BlockCopy(BitConverter.GetBytes((uint)bmp.Length), 0, bmp, 2, 4);
                Buffer.BlockCopy(BitConverter.GetBytes(pixelOff), 0, bmp, 10, 4);
                Buffer.BlockCopy(dib, 0, bmp, 14, dib.Length);
                return ConvertRasterBytesToPng(bmp);
            }
            catch { return null; }
        }

        private static byte[] ConvertRasterBytesToPng(byte[] raw)
        {
            try
            {
                using (MemoryStream ms = new MemoryStream(raw))
                {
                    BitmapDecoder dec = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    if (dec == null || dec.Frames.Count == 0) return null;
                    BitmapSource src = dec.Frames[0];
                    if (src.Format != PixelFormats.Bgra32 && src.Format != PixelFormats.Bgr32 && src.Format != PixelFormats.Bgr24)
                    {
                        FormatConvertedBitmap conv = new FormatConvertedBitmap();
                        conv.BeginInit(); conv.Source = src; conv.DestinationFormat = PixelFormats.Bgra32; conv.EndInit();
                        src = conv;
                    }
                    using (MemoryStream outMs = new MemoryStream())
                    {
                        PngBitmapEncoder enc = new PngBitmapEncoder();
                        enc.Frames.Add(BitmapFrame.Create(src));
                        enc.Save(outMs);
                        return outMs.ToArray();
                    }
                }
            }
            catch { return null; }
        }

        private static byte[] EncodeBgraToPng(byte[] bgra, int w, int h)
        {
            BitmapSource bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, bgra, w * 4);
            using (MemoryStream ms = new MemoryStream())
            {
                PngBitmapEncoder enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(bmp));
                enc.Save(ms);
                return ms.ToArray();
            }
        }

        private static int ReadBE16(BinaryReader br) { byte[] b = br.ReadBytes(2); if (b.Length < 2) throw new EndOfStreamException(); return (b[0] << 8) | b[1]; }
        private static uint ReadBE32(BinaryReader br) { byte[] b = br.ReadBytes(4); if (b.Length < 4) throw new EndOfStreamException(); return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3]; }
        private static ulong ReadBE64(BinaryReader br) { ulong hi = ReadBE32(br); ulong lo = ReadBE32(br); return (hi << 32) | lo; }
        private static double ParseDbl(string s) { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0.0; }
        private static byte ClampByte(double v) { return v <= 0 ? (byte)0 : (v >= 255 ? (byte)255 : (byte)Math.Round(v)); }

        private static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private static int IndexOfBytes(byte[] hay, byte[] needle, int start, int limit)
        {
            int max = limit - needle.Length;
            byte first = needle[0];
            for (int i = start; i <= max; i++)
            {
                if (hay[i] != first) continue;
                bool ok = true;
                for (int j = 1; j < needle.Length; j++) { if (hay[i + j] != needle[j]) { ok = false; break; } }
                if (ok) return i;
            }
            return -1;
        }

        private static long FindPatternInStream(FileStream fs, byte[] pat, long scanLimit)
        {
            const int Chunk = 256 * 1024;
            byte[] buf = new byte[Chunk];
            long pos = 0;
            while (pos < scanLimit)
            {
                fs.Seek(pos, SeekOrigin.Begin);
                int n = fs.Read(buf, 0, (int)Math.Min(Chunk, scanLimit - pos));
                if (n < pat.Length) break;
                int hit = IndexOfBytes(buf, pat, 0, n);
                if (hit >= 0) return pos + hit;
                pos += Chunk - pat.Length;
            }
            return -1;
        }
    }
}
