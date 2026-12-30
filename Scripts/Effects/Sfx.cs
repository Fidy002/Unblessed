using System.Collections.Generic;
using Godot;

namespace Unblessed;

/// The folders in res://Sounds.
public enum Sound
{
    Swing, HeavySwing, Hit, HeavyHit, Block, Hurt, Down, Dodge, Grab, Heal, Item, Magic, Roar, Growl, Death, Toll, Bell, Slam, Stomp,
    Kindle, Move, Confirm, Gore, Scrap, Splinter, Crumble, Blast, Draw, Loose, Stick, Splash,
    StoneStep, StoneLand, SoftStep, SoftLand, SnowStep, SnowLand, PawStone, PawSoft, PawSnow, PawLand,
    LeatherStep, LeatherMove, LeatherLand, PlateStep, PlateMove, PlateLand,
    ClothStep, ClothMove, ClothLand, ChainStep, ChainMove, ChainLand
}

/// Plays a random file from res://Sounds/<Sound>. To change a sound, change the files in its folder.
/// A fixed set of voices speaks all of them, one after the other: nothing is made or thrown away during a fight.
public sealed partial class Sfx : Node
{
    const int Voices = 28;

    static Sfx here;
    readonly Dictionary<Sound, AudioStream[]> files = new();
    readonly Dictionary<Sound, int> last = new();
    readonly AudioStreamPlayer3D[] voices = new AudioStreamPlayer3D[Voices];
    AudioStreamPlayer flat, music;
    string playing;
    Tween fade;

    public override void _EnterTree()
    {
        here = this;
        ProcessMode = ProcessModeEnum.Always;
        for (int i = 0; i < Voices; i++)
            AddChild(voices[i] = new AudioStreamPlayer3D { Bus = "Sounds", UnitSize = 6f, MaxDistance = 90f, AttenuationFilterCutoffHz = 20500f, PanningStrength = 0.75f, MaxDb = 0f });
        AddChild(flat = new AudioStreamPlayer { Bus = "Sounds", MaxPolyphony = 4 });
        AddChild(music = new AudioStreamPlayer { Bus = "Music" });
        foreach (Sound sound in System.Enum.GetValues<Sound>()) files[sound] = Load(sound);
    }

    static AudioStream[] Load(Sound sound)
    {
        var all = new List<AudioStream>();
        string folder = "res://Sounds/" + sound;
        foreach (string file in ResourceLoader.ListDirectory(folder))
            if (ResourceLoader.Load(folder + "/" + file) is AudioStream stream) all.Add(stream);
        return all.ToArray();
    }

    /// Larger things sound deeper: a pitch below 1.
    public static void Play(Sound sound, Vector3 at, float volume = 0.7f, float pitch = 1f)
    {
        if (here?.Pick(sound) is not AudioStream file) return;
        AudioStreamPlayer3D voice = here.Vacant();
        voice.GlobalPosition = at;
        voice.Stream = file;
        voice.VolumeLinear = volume;
        voice.PitchScale = pitch * Chance.Range(0.94f, 1.06f);
        voice.Play();
    }

    /// The same in both ears.
    public static void PlayFlat(Sound sound, float volume = 0.7f)
    {
        if (here?.Pick(sound) is not AudioStream file) return;
        here.flat.Stream = file;
        here.flat.VolumeLinear = volume;
        here.flat.Play();
    }

    /// One of res://Music, over and over. Null: silence.
    public static void Music(string name)
    {
        if (here == null || here.playing == name) return;
        here.playing = name;
        here.fade?.Kill();
        here.fade = here.CreateTween();
        if (here.music.Playing) here.fade.TweenProperty(here.music, "volume_linear", 0f, 1.6f);
        if (name == null) { here.fade.TweenCallback(Callable.From(here.music.Stop)); return; }
        here.fade.TweenCallback(Callable.From(() =>
        {
            here.music.Stream = ResourceLoader.Load<AudioStream>($"res://Music/{name}.ogg");
            if (here.music.Stream is AudioStreamOggVorbis ogg) ogg.Loop = true;
            here.music.VolumeLinear = 0f;
            here.music.Play();
        }));
        here.fade.TweenProperty(here.music, "volume_linear", 1f, 2.5f);
    }

    /// A voice that is silent, or else the one that is furthest through its sound: there only the echo is left.
    AudioStreamPlayer3D Vacant()
    {
        AudioStreamPlayer3D best = voices[0];
        float most = -1f;
        foreach (AudioStreamPlayer3D voice in voices)
        {
            if (!voice.Playing) return voice;
            float gone = voice.GetPlaybackPosition() / (float)voice.Stream.GetLength();
            if (gone > most) { most = gone; best = voice; }
        }
        return best;
    }

    /// Never the same file twice in a row, if there is another.
    AudioStream Pick(Sound sound)
    {
        AudioStream[] all = files[sound];
        if (all.Length == 0) return null;
        int next = Chance.Range(0, all.Length);
        if (all.Length > 1 && last.TryGetValue(sound, out int before) && next == before) next = (next + 1) % all.Length;
        last[sound] = next;
        return all[next];
    }
}
