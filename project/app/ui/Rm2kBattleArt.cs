using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using UniversalRPG.Rm2k.Rendering;

namespace UniversalRPG.App;

/// <summary>
/// Loads battle pictures from a game's folders (Monster, Backdrop, CharSet) as
/// textures. Palette index 0 is transparent, as in every RM2000/2003 picture.
/// A missing or unreadable file gives null and the view draws a labelled block
/// instead; nothing here is guessed.
/// </summary>
public sealed class Rm2kBattleArt
{
    private readonly string _root;
    private readonly Dictionary<string, ImageTexture?> _cache = new(StringComparer.OrdinalIgnoreCase);

    public Rm2kBattleArt(string pRoot) => _root = pRoot;

    public ImageTexture? Monster(string pName) => Load("Monster", pName, true);
    public ImageTexture? Backdrop(string pName) => Load("Backdrop", pName, false);
    public ImageTexture? BattleChar(string pName) => Load("BattleCharSet", pName, true);
    public ImageTexture? Animation(string pName, bool pLarge) => Load(pLarge ? "Battle2" : "Battle", pName, true);
    public ImageTexture? CharSet(string pName) => Load("CharSet", pName, true);

    /// <summary>One 24x32 frame of a charset: cell (index) and facing row, middle frame.</summary>
    public AtlasTexture? CharFrame(string pName, int pIndex, int pRow)
    {
        var sheet = CharSet(pName);
        if (sheet == null)
        {
            return null;
        }

        var cellX = pIndex % 4 * 72 + 24;
        var cellY = pIndex / 4 * 128 + pRow * 32;
        return new AtlasTexture { Atlas = sheet, Region = new Rect2(cellX, cellY, 24, 32) };
    }

    private ImageTexture? Load(string pFolder, string pName, bool pTransparentIndexZero)
    {
        if (string.IsNullOrEmpty(pName) || string.IsNullOrEmpty(_root))
        {
            return null;
        }

        var key = pFolder + "/" + pName;
        if (_cache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        ImageTexture? texture = null;
        var path = Find(pFolder, pName);
        if (path != null && Rm2kIndexedImage.TryLoad(path, out var image, out _))
        {
            var rgba = new byte[image.Width * image.Height * 4];
            for (var i = 0; i < image.Indices.Length; i++)
            {
                var color = image.Palette[Math.Min(image.Indices[i], image.Palette.Length - 1)];
                rgba[i * 4] = color[0];
                rgba[i * 4 + 1] = color[1];
                rgba[i * 4 + 2] = color[2];
                rgba[i * 4 + 3] = pTransparentIndexZero ? image.AlphaAt(image.Indices[i]) : (byte)255;
            }

            texture = ImageTexture.CreateFromImage(
                Image.CreateFromData(image.Width, image.Height, false, Image.Format.Rgba8, rgba));
        }

        _cache[key] = texture;
        return texture;
    }

    private string? Find(string pFolder, string pName)
    {
        foreach (var root in UniversalRPG.Rtp.Rm2kRtp.Roots(_root))
        {
            var found = FindIn(root, pFolder, pName);
            if (found != null) return found;
        }
        return null;
    }

    private static string? FindIn(string pRoot, string pFolder, string pName)
    {
        // Folder names are matched without regard to case (Linux and Android).
        string? folder = null;
        foreach (var dir in Directory.EnumerateDirectories(pRoot))
        {
            if (Path.GetFileName(dir).Equals(pFolder, StringComparison.OrdinalIgnoreCase))
            {
                folder = dir;
                break;
            }
        }

        if (folder == null)
        {
            return null;
        }

        foreach (var file in Directory.EnumerateFiles(folder))
        {
            var name = Path.GetFileName(file);
            var stem = Path.GetFileNameWithoutExtension(file);
            var ext = Path.GetExtension(file).ToLowerInvariant();
            if ((ext == ".png" || ext == ".bmp")
                && (stem.Equals(pName, StringComparison.OrdinalIgnoreCase)
                    || name.Equals(pName, StringComparison.OrdinalIgnoreCase)))
            {
                return file;
            }
        }

        return null;
    }
}
