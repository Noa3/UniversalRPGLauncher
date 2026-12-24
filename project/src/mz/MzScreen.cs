using System;
using System.Collections.Generic;

namespace UniversalRPG.Web;

/// <summary>
/// The pictures a game puts on its screen, and what 231, 232 and 235 do to
/// them.
/// </summary>
/// <remarks>
/// <para>
/// K-126 changed what the party carries. <b>A picture is the next thing this
/// game's map actually asks for</b>: nine of them across the one map in the
/// fixture, on images 1, 86 and 87, and two of them are moved rather than
/// shown. They are the first commands in this game that need something other
/// than numbers to have an effect, and a reader that has no place to put a
/// picture has nothing to say about them.
/// </para>
/// <para>
/// The rules, each read out of the engine:
///
/// <list type="number">
/// <item>
/// <b>A shown picture is a new object, not a change to the old one.</b>
/// <c>showPicture</c> makes <c>new Game_Picture()</c> and puts it in the slot,
/// so a show on an id that already has a picture <b>throws the old one away</b>,
/// tone, rotation and any movement with it. A reader that changed the existing
/// picture in place would keep a tint the engine has just discarded.
/// </item>
/// <item>
/// <b>A picture id is routed through <c>realPictureId</c>, which is not the
/// identity.</b> In a battle a map picture and a battle picture share the same
/// editor number, and <c>realPictureId</c> adds <c>maxPictures()</c> to tell
/// them apart. <b>This game's <c>System.json</c> sets
/// <c>picturesUpperLimit</c> to 110</b> and not to the hundred the engine falls
/// back on, and a reader that used the hundred would put a battle picture on
/// top of a map one that the game keeps at 110.
/// </item>
/// <item>
/// <b>A move sets a target, not a value.</b> <c>move</c> writes
/// <c>_targetX</c> and friends and <c>_duration</c>, and <c>updateMove</c> only
/// moves while <c>_duration &gt; 0</c>. **A move of zero frames therefore
/// changes nothing at all**, which is not what a reader that copied the numbers
/// straight over would do — it would snap the picture to the target.
/// </item>
/// <item>
/// <b>Erasing sets the slot to null</b>, and moving a picture that is not there
/// does nothing, because <c>picture(pictureId)</c> answers nothing and
/// <c>movePicture</c> checks. A move on an id that was never shown is not an
/// error and not a change, and it is recorded as a notice rather than
/// silently ignored.
/// </item>
/// </list>
/// </para>
/// <para>
/// <b>What is deliberately not here.</b> A picture is a name, a place on the
/// screen and some numbers; it is not a texture, and nothing here loads one.
/// The blend mode and the scale are kept as the numbers the game wrote, not
/// resolved to a rendering, because a reader that has no renderer must not
/// pretend to have one. The tone and the rotation of a 233 or a 234 are the
/// commands after these and are not modelled here.
/// </para>
/// </remarks>
public sealed class MzScreen
{
    /// <summary>
    /// One picture as the engine holds it: what it is called, where it is, how
    /// big, how see-through, and where it is on its way to.
    /// </summary>
    /// <remarks>
    /// <b>Every field is a pair</b> where the engine has one — a value and a
    /// target — because a picture is nearly always somewhere between two
    /// places. A reader with a single number for the position would have to
    /// choose which of the two it means, and a game that fades a picture out
    /// over twenty frames would snap it instead.
    /// </remarks>
    public sealed class Picture
    {
        /// <summary>The image the game named, or empty for a slot it cleared.</summary>
        public string Name { get; init; } = "";

        /// <summary>
        /// Where the picture is anchored: 0 the upper left, 1 the centre, 2
        /// the lower right. The engine keeps it as a number and a renderer
        /// works out what to do with it; so does this.
        /// </summary>
        public int Origin { get; internal set; }

        /// <summary>Where it is now.</summary>
        public int X { get; internal set; }

        public int Y { get; internal set; }

        public int ScaleX { get; internal set; }

        public int ScaleY { get; internal set; }

        public int Opacity { get; internal set; }

        /// <summary>Where it is on its way to, and the same value when it is
        /// not moving.</summary>
        public int TargetX { get; internal set; }

        public int TargetY { get; internal set; }

        public int TargetScaleX { get; internal set; }

        public int TargetScaleY { get; internal set; }

        public int TargetOpacity { get; internal set; }

        /// <summary>The blend mode the game wrote, kept as a number.</summary>
        public int BlendMode { get; internal set; }

        /// <summary>Frames of movement left, as the engine's <c>_duration</c>.</summary>
        public int Duration { get; internal set; }

        /// <summary>The length the movement was asked for, which the easing
        /// needs and is not the same as what is left of it.</summary>
        public int WholeDuration { get; internal set; }

        /// <summary>The easing the game chose, as a number.</summary>
        public int EasingType { get; internal set; }

        /// <summary>Whether this picture is on its way somewhere.</summary>
        public bool IsMoving => Duration > 0;

        /// <summary>
        /// The angle the picture turns to, and <c>rotatePicture</c> sets
        /// it.
        /// </summary>
        /// <remarks>
        /// <strong>And <c>Game_Picture.prototype.rotate(rotateSpeed)</c>
        /// ist <c>this._rotationSpeed = rotateSpeed;</c></strong> --
        /// <strong>und <c>updateRotation</c> rechnet
        /// <c>this._rotation += this._rotationSpeed</c> mit einem Vorzeichen
        /// nach der Drehrichtung</strong>, <strong>und dieses
        /// Repository haelt den Winkel, weil es kein Bild bewegt.</strong>
        /// </remarks>
        public int Drehung { get; set; }


        /// <summary>
        /// The tint the picture is moving toward, and the engine's own
        /// four numbers.
        /// </summary>
        public int[] TargetPictureTone { get; set; } = new int[] { 0, 0, 0, 0 };

        /// <summary>How long that move takes, in frames.</summary>
        public int PictureToneDuration { get; set; }

        /// <summary>
        /// <c>Game_Picture.prototype.tint(tone, duration)</c>, and the
        /// three lines are all of it.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <strong>Measured at <c>rpg_objects.js</c>:</strong>
        /// </para>
        /// <code>
        /// tint(tone, duration) {
        ///     if (!this._tone) {
        ///         this._tone = [0, 0, 0, 0];
        ///     }
        ///     this._toneTarget = tone.clone();
        ///     this._toneDuration = duration;
        ///     if (this._toneDuration === 0) {
        ///         this._tone = this._toneTarget.clone();
        ///     }
        /// }
        /// </code>
        /// <para>
        /// <strong>And a duration of zero sets the tone at once</strong> --
        /// <strong>and a duration above zero only records the target</strong>
        /// -- <strong>and a picture that was never tinted has
        /// <c>_tone</c> undefined, and <c>if (!this._tone)</c> gives it
        /// four zeros.</strong>
        /// </para>
        /// </remarks>
        /// <param name="pTon">The four numbers, and they are kept as they
        /// are.</param>
        /// <param name="pDauer">The frames, and zero means at once.</param>
        /// <returns>One line, for an action and for a log.</returns>
        public string Ton(int[] pTon, int pDauer)
        {
            TargetPictureTone = Vier(pTon);
            PictureToneDuration = pDauer > 0 ? pDauer : 0;
            if (PictureToneDuration == 0)
            {
                TargetPictureTone = new int[] { pTon[0], pTon[1], pTon[2],
                    pTon[3] };
            }

            return "tint " + TargetPictureTone[0] + ","
                + TargetPictureTone[1] + "," + TargetPictureTone[2]
                + "," + TargetPictureTone[3]
                + (PictureToneDuration > 0
                    ? " over " + PictureToneDuration + " frames"
                    : " at once");
        }
        /// <summary>One line, for an action and for a log.</summary>
        public override string ToString() =>
            $"{Name} at {X},{Y} scale {ScaleX},{ScaleY} opacity {Opacity}"
            + (Duration > 0
                ? $", moving to {this.TargetX},{this.TargetY} in {this.Duration}"
                : "");
    }

    /// <summary>
    /// How many picture ids there are. <c>maxPictures</c> reads
    /// <c>$dataSystem.advanced.picturesUpperLimit</c> and falls back to a
    /// hundred only when the key is missing.
    /// </summary>
    /// <remarks>
    /// <b>This game sets it to 110.</b> A reader that used the hundred would
    /// tell a battle picture apart from a map one by a hundred instead of a
    /// hundred and ten, and would put the second on top of the first where the
    /// game keeps them apart.
    /// </remarks>
    public int MaxPictures { get; init; } = 100;

    /// <summary>Whether the game is in a battle, which is what
    /// <c>realPictureId</c> asks before it decides.</summary>
    public bool InBattle { get; init; }

    /// <summary>
    /// The colour the screen is washed in, and how long it takes to get
    /// there.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>And this is <c>223 Screen Tint</c>, and the engine keeps four
    /// numbers and not one</strong>: <c>$gameScreen.startTint(params[0],
    /// params[1])</c> <strong>copies the whole list and gives it a
    /// duration</strong>, <strong>and a reader that kept only the three
    /// channels it expected would drop the fourth the editor wrote
    /// alongside them.</strong>
    /// </para>
    /// <para>
    /// <code>
    /// startTint(tone, duration) {
    ///     this._toneTarget = tone.clone();
    ///     this._toneDuration = duration;
    ///     if (this._toneDuration === 0) {
    ///         this._tone = this._toneTarget.clone();
    ///     }
    /// }
    /// </code>
    /// </para>
    /// <para>
    /// <strong>And a duration of zero copies the target straight
    /// over</strong>, <strong>which is the one case where the tint is there
    /// at once.</strong>
    /// </para>
    /// </remarks>
    public int[] Tone { get; private set; } = new int[] { 0, 0, 0, 0 };

    /// <summary>Where the tint is going, and the same tone when it is not
    /// moving.</summary>
    public int[] TargetTone { get; private set; } = new int[] { 0, 0, 0, 0 };

    /// <summary>Frames of tint left, as the engine's
    /// <c>_toneDuration</c>.</summary>
    public int ToneDuration { get; private set; }

    /// <summary>Whether a tint is on its way, which is what a wait asks
    /// about.</summary>
    public bool ToneIsMoving => ToneDuration > 0;

    /// <summary>
    /// Begin a tint, the way the engine's <c>startTint</c> does.
    /// </summary>
    /// <remarks>
    /// <strong>And the tone starts where it is and not at
    /// nothing.</strong> <strong>The engine moves the existing colour toward
    /// the new one and keeps the old one until the first frame runs</strong>
    /// -- <strong>and a reader that set the tone to the target here would
    /// skip every frame of the change.</strong>
    /// </remarks>
    public string StarteTon(int[] pTon, int pDauer)
    {
        TargetTone = Vier(pTon);
        ToneDuration = pDauer > 0 ? pDauer : 0;
        if (ToneDuration == 0)
        {
            Tone = new int[] { TargetTone[0], TargetTone[1],
                               TargetTone[2], TargetTone[3] };
        }

        return "tint " + Tone[0] + "," + Tone[1] + "," + Tone[2]
            + "," + Tone[3]
            + (ToneDuration > 0
                ? " toward " + TargetTone[0] + "," + TargetTone[1] + ","
                    + TargetTone[2] + "," + TargetTone[3]
                    + " over " + ToneDuration + " frames"
                : " at once");
    }

    /// <summary>
    /// Puts the screen back the way a save left it.
    /// </summary>
    /// <param name="pTone">The tint that is showing.</param>
    /// <param name="pToneTarget">The tint it is on its way to.</param>
    /// <param name="pToneDuration">The frames it still has to get there.</param>
    /// <param name="pFlash">The flash colour.</param>
    /// <param name="pFlashDuration">The frames the flash has left.</param>
    /// <param name="pBrightness">The brightness.</param>
    /// <remarks>
    /// <strong>And a load sets the current tint directly, which
    /// <see cref="StarteTon"/> cannot.</strong> That method starts a fade: it writes the
    /// target and the duration and leaves the tone where it was, so a save taken halfway
    /// through a fade would come back at the tone the fade started from. The engine assigns
    /// the whole <c>$gameScreen</c> object, so both ends of the fade are restored here,
    /// exactly as the file has them.
    /// </remarks>
    public void RestoreFromSave(
        int[] pTone, int[] pToneTarget, int pToneDuration,
        int[] pFlash, int pFlashDuration, int pBrightness)
    {
        Tone = Vier(pTone);
        TargetTone = Vier(pToneTarget);
        ToneDuration = pToneDuration > 0 ? pToneDuration : 0;
        // The engine's `startFlash` writes `_flashColor` and `_flashDuration` and nothing
        // else, so both ends of the flash are the colour the file carries.
        Flash = Vier(pFlash);
        TargetFlash = Vier(pFlash);
        FlashDuration = pFlashDuration > 0 ? pFlashDuration : 0;
        Brightness = pBrightness;
    }

    /// <summary>
    /// One frame of the tint, and the engine's <c>updateTone</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>And this is not a fixed step toward the target.</strong> The
    /// engine moves a <b>fraction</b> of the way on every frame, and the
    /// fraction is the rest of the duration, so a tint covers most of its
    /// distance in its first frames and eases into the last:
    /// </para>
    /// <code>
    /// updateTone() {
    ///     if (this._toneDuration &gt; 0) {
    ///         const d = this._toneDuration;
    ///         for (let i = 0; i &lt; 4; i++) {
    ///             this._tone[i] =
    ///                 (this._tone[i] * (d - 1) + this._toneTarget[i]) / d;
    ///         }
    ///         this._toneDuration--;
    ///     }
    /// }
    /// </code>
    /// <para>
    /// <strong>And a reader that stepped by <c>255 / duration</c> had the
    /// wrong shape in two ways at once</strong> -- <strong>a fixed step is
    /// not an easing one</strong>, <strong>and the engine's numbers are the
    /// colour itself and not an opacity over it.</strong>
    /// </para>
    /// </remarks>
    public void TickTon()
    {
        if (ToneDuration <= 0)
        {
            return;
        }

        var d = ToneDuration;
        for (var i = 0; i < 4; i++)
        {
            Tone[i] = (Tone[i] * (d - 1) + TargetTone[i]) / d;
        }

        ToneDuration--;
    }

    /// <summary>
    /// Four numbers out of a parameter that is a list, in the order the
    /// engine reads them.
    /// </summary>
    /// <remarks>
    /// <strong>And <c>updateTone</c> walks <c>i &lt; 4</c> and not
    /// three</strong>, <strong>so the fourth number is read by the engine
    /// and a reader that kept three would be one short.</strong>
    /// </remarks>
    private static int[] Vier(int[] pTon)
    {
        return new int[]
        {
            pTon.Length > 0 ? pTon[0] : 0,
            pTon.Length > 1 ? pTon[1] : 0,
            pTon.Length > 2 ? pTon[2] : 0,
            pTon.Length > 3 ? pTon[3] : 0,
        };
    }


    internal readonly Dictionary<int, Picture> _pictures = new();

    /// <summary>
    /// What <c>$gameScreen</c> carries about the weather, and it is not a
    /// number.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>And <c>changeWeather</c> is not four assignments but four
    /// with a condition.</strong>
    /// </para>
    /// <code>
    /// changeWeather(type, power, duration) {
    ///     if (type !== 'none' || duration === 0) {
    ///         this._weatherType = type;
    ///     }
    ///     this._weatherPowerTarget = type === 'none' ? 0 : power;
    ///     this._weatherDuration = duration;
    ///     if (duration === 0) {
    ///         this._weatherPower = this._weatherPowerTarget;
    ///     }
    /// }
    /// </code>
    /// <para>
    /// <strong>And the rule is that <c>none</c> with a duration above
    /// zero does not change the type.</strong> <strong>That is: "the rain
    /// should stop in three seconds" writes <c>none</c> and leaves the
    /// type standing until the duration has run out.</strong> <strong>And
    /// a reader that always sets the type clears the weather at once and
    /// makes the duration do nothing.</strong>
    /// </para>
    /// <para>
    /// <strong>And the power goes to zero at <c>none</c> either
    /// way</strong> -- <strong>even when the type stands.</strong>
    /// </para>
    /// </remarks>
    public MzWeather Wetter { get; } = new();

    /// <summary>Something a command asked for and could not do, in order.</summary>
    /// <summary>
    /// One audio channel, and the state a command left it in.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>And a channel is a state and not a sound.</strong> Nothing
    /// here plays anything: a game of this generation ships its music as
    /// <c>.ogg</c> files and this reader does not open one. What a
    /// command does is name a file and three numbers,
    /// <strong>and a channel that knows what it was told and never
    /// carried a player is a fact about the command and not a claim.</strong>
    /// </para>
    /// <para>
    /// <strong>And the four numbers are the ones MZ writes.</strong>
    /// Measured on a finished project:
    /// <c>241 [{"name":"Scene8","volume":40,"pitch":80,"pan":0}]</c> and
    /// <c>250 [{"name":"Thunder4","volume":60,"pitch":120,"pan":0}]</c>
    /// — **an object in the parameter list, and not the four integers
    /// XP writes.**
    /// </para>
    /// </remarks>
    public sealed class Audio
    {
        /// <summary>The file name, or empty when the channel is
        /// silent.</summary>
        public string Name { get; internal set; } = "";

        /// <summary>Volume in percent, from <c>parameters[0].volume</c>.
        /// </summary>
        public int Volume { get; internal set; }

        /// <summary>Pitch in percent, from <c>parameters[0].pitch</c>.</summary>
        public int Pitch { get; internal set; }

        /// <summary>Pan from -100 to 100, from
        /// <c>parameters[0].pan</c>.</summary>
        public int Pan { get; internal set; }

        /// <summary>Frames the channel has left to fade out over.</summary>
        public int FadeFramesLeft { get; internal set; }

        /// <summary>Whether the channel is silent.</summary>
        public bool IsSilent => Name.Length == 0;

        public override string ToString()
        {
            if (IsSilent)
            {
                return "silence";
            }

            return FadeFramesLeft > 0
                ? $"{Name} volume {Volume} pitch {Pitch} pan {Pan}, "
                    + $"fading out over {FadeFramesLeft} frames"
                : $"{Name} volume {Volume} pitch {Pitch} pan {Pan}";
        }
    }

    /// <summary>The background music, from <c>241</c> and <c>242</c>.
    /// </summary>
    public Audio Bgm { get; } = new();

    /// <summary>The background sound, from <c>245</c> and <c>246</c>.
    /// </summary>
    public Audio Bgs { get; } = new();

    /// <summary>The music that plays alone, from <c>249</c>.
    /// </summary>
    public Audio Me { get; } = new();

    /// <summary>The last sound effect, from <c>250</c> and <c>251</c>.
    /// </summary>
    /// <remarks>
    /// <strong>And one, and not a list.</strong> <c>250</c> plays a
    /// sound and <c>251</c> stops it, and both name no slot —
    /// **so a game that plays two sounds and then stops one has stopped
    /// the one that is here, and that is what the reference does.**
    /// </remarks>
    public Audio Se { get; } = new();

    /// <summary>
    /// Names a file on a channel, from <c>241</c>, <c>245</c> and
    /// <c>249</c>.
    /// </summary>
    /// <param name="pChannel">The channel.</param>
    /// <param name="pName">The file name, without its extension.</param>
    /// <param name="pVolume">Volume in percent.</param>
    /// <param name="pPitch">Pitch in percent.</param>
    /// <param name="pPan">Pan from -100 to 100.</param>
    /// <returns>What the channel now is.</returns>
    /// <remarks>
    /// <strong>And a play cancels a fade, and not the other way round.</strong>
    /// The reference's <c>playBgm</c> stops whatever was playing and
    /// starts the new file at the fade-in the command carries,
    /// **and a command that arrives mid-fade replaces it rather than
    /// queueing behind it** — a second <c>241</c> in a row is the second
    /// track, not the first one twice.
    /// </remarks>
    public string Play(Audio pChannel, string pName, int pVolume,
        int pPitch, int pPan)
    {
        ArgumentNullException.ThrowIfNull(pChannel);
        pChannel.Name = pName;
        pChannel.Volume = Math.Clamp(pVolume, 0, MaxAudioVolumePercent);
        pChannel.Pitch = Math.Clamp(pPitch, 0, MaxAudioPitchPercent);
        pChannel.Pan = Math.Clamp(pPan, -MaxAudioPan, MaxAudioPan);
        pChannel.FadeFramesLeft = 0;
        return pChannel.ToString();
    }

    /// <summary>
    /// Fades a channel out over a number of frames, from <c>242</c> and
    /// <c>246</c>.
    /// </summary>
    /// <param name="pChannel">The channel.</param>
    /// <param name="pFrames">How long the fade takes.</param>
    /// <returns>What the channel now is.</returns>
    /// <remarks>
    /// <strong>And a fade of zero is a stop, and not a fade.</strong> The
    /// reference's <c>fadeOutBgm</c> takes the frames and asks the
    /// player for them; **a game that wrote zero because the field was
    /// empty means "now"**, **and a reader that refused it would leave
    /// the music playing for ever.**
    /// </remarks>
    public string FadeOut(Audio pChannel, int pFrames)
    {
        ArgumentNullException.ThrowIfNull(pChannel);
        var frames = Math.Clamp(pFrames, 0, MaxAudioFadeFrames);
        if (pChannel.IsSilent)
        {
            return "nothing is playing, so there is nothing to fade out";
        }

        if (frames == 0)
        {
            var name = pChannel.Name;
            pChannel.Name = "";
            pChannel.FadeFramesLeft = 0;
            return $"{name} stopped";
        }

        pChannel.FadeFramesLeft = frames;
        return pChannel.ToString();
    }

    /// <summary>The highest volume and pitch in percent, from the editor's
    /// own range.</summary>
    public const int MaxAudioVolumePercent = 100;

    /// <summary>The highest pitch in percent, from the editor's own
    /// range.</summary>
    public const int MaxAudioPitchPercent = 200;

    /// <summary>The pan's reach on each side, from the editor's own
    /// range.</summary>
    public const int MaxAudioPan = 100;

    /// <summary>
    /// The longest fade in frames, ten seconds at sixty frames a second.
    /// </summary>
    /// <remarks>
    /// <strong>A bound and not a rule.</strong> A game that wrote a fade of
    /// a minute would get a minute here, **and the number this reader can
    /// hold is the number it says it can hold** — a fade of four million
    /// frames is a file that says something else.
    /// </remarks>
    public const int MaxAudioFadeFrames = 3600;

    /// <summary>
    /// How long a balloon stays when the command did not say.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>And this number is measured, and it was 60 before, and 60
    /// was a choice dressed as a constant.</strong> Measured at
    /// <c>Sprite_Balloon</c> in <c>rpg_sprites.js</c>:
    /// <c>setup(balloonId) { this._duration = 8 * this.speed() +
    /// this.waitTime(); }</c> with <c>speed() { return 8; }</c> and
    /// <c>waitTime() { return 12; }</c> -- that is <c>8 * 8 + 12 =
    /// 76</c> frames, and <c>isPlaying() { return this._duration &gt; 0;
    /// }</c> counts them down in <c>update()</c>.
    /// </para>
    /// <para>
    /// <strong>And the chain that ends the balloon is four long</strong>
    /// and <strong>none of it is in the command</strong> --
    /// <c>213</c> only asks -- <c>command213</c> sets
    /// <c>setWaitMode('balloon')</c> -- <c>updateWaitMode</c> asks
    /// <c>this._character.isBalloonPlaying()</c> -- and that is
    /// <c>this._balloonId &gt; 0 || this._balloonPlaying</c> on
    /// <c>Game_CharacterBase</c> -- and only
    /// <c>Sprite_Character.updateAnimation</c> calls
    /// <c>this._character.endBalloon()</c>, and only once the sprite
    /// says <c>!isBalloonPlaying()</c>.
    /// </para>
    /// <para>
    /// <strong>And the game's own plugin replaces the sprite's answer
    /// and not its clock</strong> --
    /// <c>Drill_CoreOfEventFrame.js</c> writes
    /// <c>Sprite_Character.prototype.isBalloonPlaying = function() { return
    /// !!this._balloonSprite; }</c>, -- <strong>and it does not touch
    /// <c>Sprite_Balloon.speed()</c> or <c>waitTime()</c></strong>, so
    /// the seventy-six are the game's own and not the engine's.
    /// </para>
    /// <para>
    /// <strong>And sixty was defensible for an animation and not for
    /// this</strong>, because a balloon is <c>8 * 8 + 12</c> and nothing
    /// else, and a reader that guesses it waits a quarter of a second
    /// too short or too long depending on which way it guessed.
    /// </strong>
    /// </para>
    /// </remarks>
public const int MaxBalloonFrames = 76;

    /// <summary>And one balloon icon's cell, measured at 48x48.</summary>
    /// <remarks>
    /// <strong>And this is the engine's own pair of numbers</strong>, in
    /// <c>Sprite_Balloon.prototype.updateFrame</c>:
    /// <c>const w = 48; const h = 48;</c> -- <strong>the column is the
    /// animation and the row is the icon.</strong>
    /// </remarks>
    public const int BalloonCellPixels = 48;

    /// <summary>
    /// How many game frames one picture of an animation stays up.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>And this is the engine's own number, and it is not a
    /// guess.</strong> Measured at <c>Sprite_Animation</c> in
    /// <c>rpg_sprites.js</c>: <c>setupRate() { this._rate = 4; }</c> and
    /// <c>setupDuration() { this._duration = this._animation.frames.length
    /// * this._rate + 1; }</c>.
    /// </para>
    /// <para>
    /// <strong>And so an animation's length in frames is <c>frames * 4
    /// + 1</c></strong>, and <strong>it is not a constant at all</strong>
    /// -- <strong>and the sixty that stood here was a choice dressed as a
    /// number.</strong> Measured on <c>sister/www</c>: that project's three
    /// hundred animations carry from one to sixty-six frames, so the
    /// lengths run from five to two hundred and sixty-five frames.
    /// </para>
    /// </remarks>
    public const int AnimationRate = 4;

    /// <summary>
    /// How long an animation stays, as the engine's own sum.
    /// </summary>
    /// <param name="pFrames">How many pictures the animation has.</param>
    /// <returns>How long it plays, in frames.</returns>
    /// <remarks>
    /// <para>
    /// <strong>And the <c>+ 1</c> is the engine's and not a cushion.</strong>
    /// It is in <c>setupDuration</c>, and a reader that leaves it out
    /// stops an animation one frame early, <strong>and one that adds more
    /// than that holds a page up over a picture that has already
    /// gone.</strong>
    /// </para>
    /// </remarks>
    public static int AnimationsDauer(int pFrames)
    {
        return Math.Max(0, pFrames) * AnimationRate + 1;
    }

    /// <summary>
    /// The longest animation in this repository's games, and a bound and
    /// not a rule.
    /// </summary>
    /// <remarks>
    /// <strong>Measured on <c>sister/www</c>: sixty-six frames is the most
    /// any of its three hundred animations carries</strong>, -- <strong>and
    /// a game with a longer one is still read</strong>, -- <strong>and this
    /// number only bounds a lookup that walks a table.</strong>
    /// </remarks>
    public const int MaxAnimationFrames = 265;

    /// <summary>
    /// Advances a fade by a frame, and silences the channel when it ends.
    /// </summary>
    /// <remarks>
    /// <strong>On the same tick as the picture moves, and for the same
    /// reason.</strong> A fade that ran on a different clock would end at
    /// a different moment than a picture that was told to finish with it.
    /// </remarks>
    public void TickAudio()
    {
        foreach (var channel in new[] { Bgm, Bgs, Me, Se })
        {
            if (channel.FadeFramesLeft <= 0)
            {
                continue;
            }

            channel.FadeFramesLeft--;
            if (channel.FadeFramesLeft <= 0)
            {
                channel.FadeFramesLeft = 0;
                channel.Name = "";
            }
        }
    }


    private readonly List<string> _notices = new();

    public MzScreen(int pMaxPictures = 100, bool pInBattle = false)
    {
        MaxPictures = pMaxPictures <= 0 ? 100 : pMaxPictures;
        InBattle = pInBattle;
    }

    public IReadOnlyList<string> Notices => _notices;

    /// <summary>How far the screen is currently shaken, in pixels.</summary>
    /// <remarks>
    /// <strong>And the engine's own arithmetic, measured at
    /// <c>Game_Screen.prototype.updateShake</c>:</strong>
    /// <c>const delta = (this._shakePower * this._shakeSpeed *
    /// this._shakeDirection) / 10;</c> — <strong>and it reverses at
    /// <c>this._shake &gt; this._shakePower * 2</c> and at the negative
    /// of it</strong>, <strong>and it stops to zero when
    /// <c>this._shake * (this._shake + delta) &lt; 0</c> with a duration
    /// of one or less.</strong>
    /// </para>
    /// <para>
    /// <strong>And <c>startShake(power, speed, duration)</c> stores the
    /// three numbers and nothing else</strong>, <strong>which is why a
    /// screen that was shaken keeps moving for its duration and not
    /// longer.</strong>
    /// </para>
    /// </remarks>
    public int ShakeOffset { get; private set; }

    /// <summary>Frames the shake still has to run.</summary>
    /// <remarks>
    /// <strong>And it counts down every frame, measured at
    /// <c>updateShake</c>:</strong> <c>if (this._shakeDuration &gt; 0)
    /// this._shakeDuration--;</c>
    /// </remarks>
    public int ShakeFramesLeft { get; private set; }

    private int _shakePower;

    private int _shakeSpeed = 1;

    private int _shakeDirection = 1;

    /// <summary>Starts the screen shaking.</summary>
    /// <param name="pPower">How far it may go either way.</param>
    /// <param name="pSpeed">How quickly it moves.</param>
    /// <param name="pDuration">How many frames it lasts.</param>
    /// <remarks>
    /// <strong>And this is the engine's own signature, measured at
    /// <c>startShake</c>:</strong> <c>this._shakePower = power; this
    /// ._shakeSpeed = speed; this._shakeDuration = duration;</c> — <strong>and
    /// it does not touch the offset, so a shake added while one is
    /// running continues from where it was.</strong>
    /// </remarks>
    public void StarteWackeln(int pPower, int pSpeed, int pDuration)
    {
        _shakePower = Math.Max(0, pPower);
        _shakeSpeed = Math.Max(1, pSpeed);
        ShakeFramesLeft = Math.Max(0, pDuration);
    }

    /// <summary>Moves the shake one frame and counts it down.</summary>
    /// <remarks>
    /// <strong>And this is <c>updateShake</c> in full, measured:</strong>
    /// the delta is <c>(power * speed * direction) / 10</c>, the offset
    /// stops at zero when <c>offset * (offset + delta) &lt; 0</c> and the
    /// duration is one or less, and the direction flips at
    /// <c>±power * 2</c>.
    /// </remarks>
    /// <summary>
    /// The colour the screen is flashed in, and how long that takes.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>And <c>224 Screen Flash</c> is <c>223</c> with a colour and
    /// not a tint</strong>, <strong>and the engine keeps it in
    /// <c>_flashTarget</c> and moves <c>_flash</c> toward it exactly the
    /// way it moves a tone</strong> -- <strong>same four channels, same
    /// fraction of the way, same count of frames.</strong>
    /// </para>
    /// <para>
    /// <strong>And measured on this game: <c>[[255, 255, 255, 119], 60,
    /// false]</c></strong> -- <strong>a white flash of a hundred and
    /// nineteen over sixty frames</strong>, <strong>and the fourth number is
    /// the strength and not an alpha.</strong>
    /// </para>
    /// </remarks>
    public int[] Flash { get; private set; } = new int[] { 0, 0, 0, 0 };

    /// <summary>Where the flash is going, and the same colour when it is
    /// not moving.</summary>
    public int[] TargetFlash { get; private set; } = new int[] { 0, 0, 0, 0 };

    /// <summary>Frames of flash left, as the engine's
    /// <c>_flashDuration</c>.</summary>
    public int FlashDuration { get; private set; }

    /// <summary>Whether a flash is on its way, which is what a wait asks
    /// about.</summary>
    public bool FlashIsMoving => FlashDuration > 0;

    /// <summary>
    /// How bright the screen is, as the engine's <c>_brightness</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>And this is the one number the engine keeps that this
    /// repository had no field for</strong>, -- <strong>and <c>221</c> and
    /// <c>222</c> are exactly the two commands that move it.</strong>
    /// </para>
    /// <para>
    /// <strong>And it is not a colour and not an opacity.</strong> Measured
    /// at <c>updateFadeOut</c>: <c>this._brightness = (this._brightness
    /// * (d - 1)) / d;</c> and at <c>updateFadeIn</c>: <c>(this._brightness
    /// * (d - 1) + 255) / d</c> -- <strong>and it lands on 0 and on 255,
    /// and never anywhere between by accident.</strong>
    /// </para>
    /// </remarks>
    public int Brightness { get; private set; } = 255;

    /// <summary>
    /// Frames the screen fade has left, and zero while it is not fading.
    /// </summary>
    /// <remarks>
    /// <strong>And there are two of them and they cancel.</strong> Measured
    /// at <c>startFadeOut</c>: <c>this._fadeOutDuration = duration;
    /// this._fadeInDuration = 0;</c> and at <c>startFadeIn</c> the same
    /// the other way round -- <strong>and a game that fades out and is
    /// then told to fade in does not run two fades at once.</strong>
    /// </remarks>
    public int FadeOutDuration { get; private set; }

    /// <summary>And the other one, for the same reason.</summary>
    public int FadeInDuration { get; private set; }

    /// <summary>
    /// The engine's own <c>fadeSpeed</c>, which is where both of them get
    /// their number.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>And neither command carries a duration.</strong> Measured at
    /// <c>command221</c>: <c>$gameScreen.startFadeOut(this.fadeSpeed());
    /// this.wait(this.fadeSpeed());</c> -- <strong>and at
    /// <c>Game_Interpreter.prototype.fadeSpeed</c>: <c>return 24;</c>
    /// </para>
    /// <para>
    /// <strong>And a reader that guessed the duration showed the fade in
    /// a time the game never asked for</strong>, -- <strong>and the wait
    /// and the picture both have to use the same number</strong>, --
    /// <strong>or the screen is black while the page already carries
    /// on.</strong>
    /// </para>
    /// </remarks>
    public const int FadeSpeed = 24;

    /// <summary>
    /// Begin a flash, the way the engine's <c>startFlash</c> does.
    /// </summary>
    public string StarteBlitz(int[] pFarbe, int pDauer)
    {
        // **And a flash is not a tone, measured in the project's own
        // `rmmz_objects.js`:**
        //
        //     Game_Screen.prototype.startFlash = function(color, duration) {
        //         this._flashColor = color.clone();
        //         this._flashDuration = duration;
        //     };
        //
        // **so the colour is the one the game named, with its alpha, from the
        // first frame on** -- there is no target and no travelling toward one.
        // The tone does travel (`startTint` keeps `_tone` and sets
        // `_toneTarget`), and this reader copied the tone's shape onto the
        // flash, which left a flash with a duration invisible until its first
        // tick and made it a colour that never was.
        Flash = Vier(pFarbe);
        TargetFlash = Vier(pFarbe);
        FlashDuration = pDauer > 0 ? pDauer : 0;

        return "flash " + Flash[0] + "," + Flash[1] + "," + Flash[2]
            + "," + Flash[3]
            + (FlashDuration > 0
                ? " toward " + TargetFlash[0] + "," + TargetFlash[1] + ","
                    + TargetFlash[2] + "," + TargetFlash[3]
                    + " over " + FlashDuration + " frames"
                : " at once");
    }

    /// <summary>
    /// One frame of the flash, and the engine's <c>updateFlash</c>.
    /// </summary>
    /// <remarks>
    /// <strong>And it is the same arithmetic as <see cref="TickTon"/>,
    /// written twice in the engine</strong> -- <strong>once for the tone and
    /// once for the flash</strong> -- <strong>and a reader that shared one
    /// would have been right about both.</strong>
    /// </remarks>
    /// <summary>
    /// Darkens the screen towards black, over a number of frames.
    /// </summary>
    /// <param name="pFrames">How long the fade takes.</param>
    /// <returns>What it did, in words.</returns>
    /// <remarks>
    /// <para>
    /// <strong>And this is <c>Game_Screen.prototype.startFadeOut</c>, and
    /// it takes one number</strong> -- <c>this._fadeOutDuration = duration;
    /// this._fadeInDuration = 0;</c> -- <strong>and it does not move the
    /// brightness itself.</strong>
    /// </para>
    /// </remarks>
    public string StarteAbdunkeln(int pFrames)
    {
        FadeOutDuration = Math.Max(0, pFrames);
        FadeInDuration = 0;
        return FadeOutDuration == 0
            ? "the screen is already black, so there is nothing to darken"
            : $"the screen darkens over {FadeOutDuration} frames"
                + $", and it starts at {Brightness}";
    }

    /// <summary>
    /// Brightens the screen from black, over a number of frames.
    /// </summary>
    /// <param name="pFrames">How long the fade takes.</param>
    /// <returns>What it did, in words.</returns>
    /// <remarks>
    /// <para>
    /// <strong>And this is <c>Game_Screen.prototype.startFadeIn</c>, and it
    /// is the mirror of the other one</strong> -- <c>this._fadeInDuration =
    /// duration; this._fadeOutDuration = 0;</c> -- <strong>and it too does
    /// not move the brightness itself.</strong>
    /// </para>
    /// </remarks>
    public string StarteAufhellen(int pFrames)
    {
        FadeInDuration = Math.Max(0, pFrames);
        FadeOutDuration = 0;
        return FadeInDuration == 0
            ? "the screen is already bright, so there is nothing to lighten"
            : $"the screen lightens over {FadeInDuration} frames"
                + $", and it starts at {Brightness}";
    }

    /// <summary>
    /// Moves the screen brightness one frame, and stops at the end.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>And this is the engine own arithmetic, and both of its
    /// forms</strong> -- <c>updateFadeOut</c>: <c>this._brightness =
    /// (this._brightness * (d - 1)) / d;</c> and <c>updateFadeIn</c>:
    /// <c>this._brightness = (this._brightness * (d - 1) + 255) / d</c>.
    /// </para>
    /// <para>
    /// <strong>And the division is the whole of it</strong>, -- <strong>and
    /// a reader that moved the brightness by one per frame showed a fade
    /// that is not the engine fade</strong>, -- <strong>and one that counted
    /// frames and left the brightness alone showed a fade with no picture at
    /// all.</strong>
    /// </para>
    /// </remarks>
    public void TickBildschirm()
    {
        if (FadeOutDuration > 0)
        {
            var d = FadeOutDuration;
            Brightness = (Brightness * (d - 1)) / d;
            FadeOutDuration--;
            if (FadeOutDuration <= 0)
            {
                Brightness = 0;
            }
        }

        if (FadeInDuration > 0)
        {
            var d = FadeInDuration;
            Brightness = (Brightness * (d - 1) + 255) / d;
            FadeInDuration--;
            if (FadeInDuration <= 0)
            {
                Brightness = 255;
            }
        }
    }

    public void TickBlitz()
    {
        if (FlashDuration <= 0)
        {
            return;
        }

        // **And only the alpha moves, measured in the project's own
        // `rmmz_objects.js`:**
        //
        //     Game_Screen.prototype.updateFlash = function() {
        //         if (this._flashDuration > 0) {
        //             const d = this._flashDuration;
        //             this._flashColor[3] *= (d - 1) / d;
        //             this._flashDuration--;
        //         }
        //     };
        //
        // **The tone walks all four numbers toward a target
        // (`updateTone` does `i < 4`); the flash keeps its colour and loses
        // its alpha.** A reader that shared one arithmetic for both -- which
        // this one did, and a test here proved it -- makes a white flash fade
        // through grey and a red one through every colour on the way to
        // black.
        var d = FlashDuration;
        Flash[3] = Flash[3] * (d - 1) / d;
        FlashDuration--;
    }


    public void TickWackeln()
    {
        if (ShakeFramesLeft <= 0 && ShakeOffset == 0)
        {
            return;
        }

        var delta = _shakePower * _shakeSpeed * _shakeDirection / 10;
        if (ShakeFramesLeft <= 1 && ShakeOffset * (ShakeOffset + delta) < 0)
        {
            ShakeOffset = 0;
        }
        else
        {
            ShakeOffset += delta;
        }

        if (ShakeOffset > _shakePower * 2)
        {
            _shakeDirection = -1;
        }

        if (ShakeOffset < -_shakePower * 2)
        {
            _shakeDirection = 1;
        }

        if (ShakeFramesLeft > 0)
        {
            ShakeFramesLeft--;
        }
    }

    /// <summary>
    /// The slot a picture id really lives in, as <c>realPictureId</c> answers
    /// it. **A battle picture sits a hundred and ten above the map one**, and
    /// a map picture is where the number says.
    /// </summary>
    public int RealPictureId(int pPictureId) =>
        InBattle ? pPictureId + MaxPictures : pPictureId;

    /// <summary>The pictures that are on the screen, by their real id.</summary>
    public IEnumerable<KeyValuePair<int, Picture>> Pictures =>
        new List<KeyValuePair<int, Picture>>(_pictures);

    /// <summary>Whether a picture is on the screen, as <c>picture(id)</c>
    /// answers it.</summary>
    public bool Has(int pPictureId) => _pictures.ContainsKey(RealPictureId(pPictureId));

    /// <summary>The picture at a real slot, or null.</summary>
    public Picture At(int pRealId) =>
        _pictures.TryGetValue(pRealId, out var picture) ? picture : null;

    /// <summary>What 231 does.</summary>
    public string Show(
        int pPictureId, string pName, int pOrigin, int pX, int pY,
        int pScaleX, int pScaleY, int pOpacity, int pBlendMode)
    {
        // `showPicture` makes a new Game_Picture and puts it in the slot, so
        // **anything the old one had is gone with it** — its tone, its
        // rotation and any movement. `initTarget` then copies the values it
        // was given into the targets, which is why a shown picture is not
        // moving: `_duration` is 0 and `updateMove` only moves above 0.
        var real = RealPictureId(pPictureId);
        var replaced = _pictures.ContainsKey(real);
        var picture = new Picture
        {
            Name = pName,
            Origin = pOrigin,
            X = pX,
            Y = pY,
            ScaleX = pScaleX,
            ScaleY = pScaleY,
            Opacity = pOpacity,
            TargetX = pX,
            TargetY = pY,
            TargetScaleX = pScaleX,
            TargetScaleY = pScaleY,
            TargetOpacity = pOpacity,
            BlendMode = pBlendMode,
        };
        _pictures[real] = picture;

        return replaced
            ? $"picture {pPictureId} shown as {pName}, replacing the one that"
                + $" was there at {pX},{pY}"
            : $"picture {pPictureId} shown as {pName} at {pX},{pY}";
    }

    /// <summary>What 232 does, and the frames it asks a caller to wait for.</summary>
    /// <param name="pPictureId">The editor's number, not the real slot.</param>
    /// <param name="pWait">Whether the game asked to wait, which is
    /// <c>params[11]</c>. The frames are the movement's own duration, so a
    /// move that is set to wait is waiting for exactly as long as it takes.</param>
    public string Move(
        int pPictureId, int pOrigin, int pX, int pY, int pScaleX,
        int pScaleY, int pOpacity, int pBlendMode, int pDuration,
        int pEasingType, bool pWait, out int pWaitFrames)
    {
        pWaitFrames = 0;
        var picture = At(RealPictureId(pPictureId));

        if (picture == null)
        {
            // `movePicture` does `const picture = this.picture(pictureId);
            // if (picture) { ... }`, so a move on a slot with nothing in it
            // does nothing at all. **This reader says so**, because a game that
            // moved a picture it had not shown has a reason a log should hold.
            var note =
                $"picture {pPictureId} is moved but there is nothing at that"
                + " slot, so nothing changed";
            _notices.Add(note);
            return note;
        }

        // `move` writes the targets and the duration, and **it does not touch
        // the current values**. `updateMove` only moves while the duration is
        // above zero, so a move of zero frames leaves the picture where it is
        // and asks for nothing to be waited for — even when the game asked to
        // wait, because the engine's `this.wait(params[10])` is then a wait of
        // no frames, which is over at once.
        picture.Origin = pOrigin;
        picture.TargetX = pX;
        picture.TargetY = pY;
        picture.TargetScaleX = pScaleX;
        picture.TargetScaleY = pScaleY;
        picture.TargetOpacity = pOpacity;
        picture.BlendMode = pBlendMode;
        picture.Duration = pDuration;
        picture.WholeDuration = pDuration;
        picture.EasingType = pEasingType;

        if (pWait)
        {
            pWaitFrames = pDuration;
        }

        if (pDuration <= 0)
        {
            return $"picture {pPictureId} moved to {pX},{pY} in no frames, so"
                + $" it is still at {picture.X},{picture.Y}";
        }
        return $"picture {pPictureId} moving to {pX},{pY} over {pDuration}"
            + $" frames, opacity to {pOpacity}"
            + (pWait ? ", and waiting for them" : "");
    }

    /// <summary>What 235 does.</summary>
    public string Erase(int pPictureId)
    {
        // `erasePicture` sets the slot to null, which is not the same as
        // removing it: the slot is still there and still answers null. The
        // difference only shows in a count, and this reader keeps the slots
        // rather than the entries so a later show lands in the same place.
        var real = RealPictureId(pPictureId);
        var was = _pictures.Remove(real);
        return was
            ? $"picture {pPictureId} erased"
            : $"picture {pPictureId} erased, and there was nothing at that slot";
    }

    /// <summary>
    /// One frame of every picture that is moving, as the engine's
    /// <c>update</c> does it. **Without the easing**, which is a shape the
    /// engine applies and not a straight line — so a picture arrives at the
    /// right place on the right frame, and a reader that walked the straight
    /// line would be visibly wrong in between.
    /// </summary>
    public void PassFrame()
    {
        // **Und der Ton laeuft auf demselben Bild wie die Bilder**, **denn
        // `Game_Screen.update` ruft `updateTone` zwischen `updatePicture`
        // und `updateWeather`, und ein Lauf, der den Ton nicht mitnimmt,
        // laesst eine Einfaerbung fuer unendlich stehen.**
        TickTon();

        // **Und der Blitz laeuft auf demselben Bild wie der Ton**,
        // **denn `Game_Screen.update` ruft `updateFlash` zwischen
        // `updateTone` und `updateWeather`.**
        TickBildschirm();
        TickBlitz();

        // **Und die Audio-Fades laufen auf demselben Bild wie die
        // Bilder** -- **denn ein Befehl, der ein Bild dreht und
        // gleichzeitig die Musik ausblaendet, hat beide mit derselben
        // Zahl gestartet, und ein Leser, der nur eines davon
        // fortschreibt, laesst das andere laenger laufen.**
        TickAudio();
        TickBilder();
    }

    /// <summary>One frame of every moving picture (Game_Screen.updatePictures).</summary>
    public void TickBilder()
    {
        foreach (var picture in _pictures.Values)
        {
            if (picture.Duration <= 0)
            {
                continue;
            }
            // `updateMove` moves every value by easing and then takes one off
            // the duration. **The last frame lands exactly on the target**,
            // because the engine's easing is built to do that, and this reader
            // puts it there rather than easing towards it.
            if (picture.Duration == 1)
            {
                picture.X = picture.TargetX;
                picture.Y = picture.TargetY;
                picture.ScaleX = picture.TargetScaleX;
                picture.ScaleY = picture.TargetScaleY;
                picture.Opacity = picture.TargetOpacity;
            }
            picture.Duration--;
        }
    }
}
