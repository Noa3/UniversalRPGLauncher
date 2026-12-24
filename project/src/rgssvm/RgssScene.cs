using System;
using System.Collections.Generic;
using UniversalRPG.RubyVm;

namespace UniversalRPG.RgssVm;

public enum RgssGen { Xp, Vx, Ace }

/// <summary>Pixels owned by one Ruby Bitmap.</summary>
public sealed class BitmapData
{
    public Surface? S;
    public bool Disposed => S == null;
    public RObject? FontObj;
    public FontData Font = new();
    public RObject? RectObj;
    public int Width => S?.W ?? 0;
    public int Height => S?.H ?? 0;
}

public abstract class Drawable
{
    public int Id;
    public bool Disposed;
    public int Z;
    public bool Visible = true;
    public ViewportData? Viewport;
    public RObject? Self;
}

public sealed class ViewportData : Drawable
{
    public RObject RectObj = null!; public RObject ColorObj = null!; public RObject ToneObj = null!;
    public RectData Rect => (RectData)RectObj.Data!; public ColorData Color => (ColorData)ColorObj.Data!; public ToneData Tone => (ToneData)ToneObj.Data!;
    public int Ox, Oy;
    public ColorData? FlashColor; public int FlashDuration, FlashCount;
}

public sealed class SpriteData : Drawable
{
    public BitmapData? Bitmap; public RObject? BitmapObj;
    public RObject SrcRectObj = null!, ColorObj = null!, ToneObj = null!;
    public RectData SrcRect => (RectData)SrcRectObj.Data!; public ColorData Color => (ColorData)ColorObj.Data!; public ToneData Tone => (ToneData)ToneObj.Data!;
    public int X, Y, Ox, Oy, BushDepth, BushOpacity = 128, Opacity = 255, WaveAmp, WaveLength = 180, WaveSpeed = 360;
    public double WavePhase;
    public double ZoomX = 1, ZoomY = 1, Angle; public bool Mirror;
    public BlendMode Blend;
    public ColorData? FlashColor; public int FlashDuration, FlashCount;
}

public sealed class PlaneData : Drawable
{
    public BitmapData? Bitmap; public RObject? BitmapObj;
    public RObject ColorObj = null!, ToneObj = null!;
    public ColorData Color => (ColorData)ColorObj.Data!; public ToneData Tone => (ToneData)ToneObj.Data!;
    public int Ox, Oy, Opacity = 255; public double ZoomX = 1, ZoomY = 1; public BlendMode Blend;
}

public sealed class WindowData : Drawable
{
    public BitmapData? Skin; public RObject? SkinObj; public BitmapData? Contents; public RObject? ContentsObj;
    public RObject CursorRectObj = null!, ToneObj = null!;
    public RectData CursorRect => (RectData)CursorRectObj.Data!; public ToneData Tone => (ToneData)ToneObj.Data!;
    public int X, Y, Width, Height, Ox, Oy, Opacity = 255, BackOpacity = 255, ContentsOpacity = 255, Openness = 255;
    public int Padding = 12, PaddingBottom = 12;
    public bool Active = true, Pause, Stretch = true, ArrowsVisible = true;
    public int Counter;
}

public sealed class TilemapData : Drawable
{
    public BitmapData? Tileset; public RObject? TilesetObj;
    public RArray AutotilesArr = new(new object?[7]); public RArray BitmapsArr = new(new object?[9]);
    public RObject? MapDataObj, PrioritiesObj, FlagsObj;
    public TableData? MapData => (TableData?)MapDataObj?.Data;
    public TableData? Priorities => (TableData?)PrioritiesObj?.Data;
    public TableData? Flags => (TableData?)FlagsObj?.Data;
    public int Ox, Oy;
}
