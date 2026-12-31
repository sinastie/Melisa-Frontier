using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Content.Shared._LuaM.RpPanel;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Robust.Shared.Audio;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._Technovoid.Diseases;

public sealed partial class DiseaseSystem
{
    [Dependency] private IResourceManager _resources = default!;

    private const int MaxOwn = 100;
    private const int MaxOwnSymptoms = 16;
    private const int MaxLines = 12;
    private const int MaxText = 200;
    private const int MaxAbout = 600;
    private const int MaxIdLength = 64;
    private static readonly ResPath BookPath = new("/technovoid_diseases.json");
    private static readonly TimeSpan BookStep = TimeSpan.FromSeconds(2);
    private static readonly EntProtoId OwnAmpoule = "TechnovoidAmpouleOwn";
    private static readonly ProtoId<DamageTypePrototype>[] FrailTypes = ["Blunt", "Slash", "Piercing"];

    private static readonly JsonSerializerOptions BookJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, false) },
    };

    private readonly Dictionary<string, TechnovoidDiseasePrototype> _own = new();
    private readonly HashSet<string> _off = new();
    private (DateTime Time, long Length)? _bookStamp;
    private TimeSpan _nextBook;

    public bool TryGet(string id, [NotNullWhen(true)] out TechnovoidDiseasePrototype? proto)
    {
        proto = null;
        return !_off.Contains(id) && (_own.TryGetValue(id, out proto) || _prototypes.TryIndex(id, out proto));
    }

    public IEnumerable<TechnovoidDiseasePrototype> GetAll()
    {
        return _prototypes.EnumeratePrototypes<TechnovoidDiseasePrototype>()
            .Where(proto => !_own.ContainsKey(proto.ID) && !_off.Contains(proto.ID))
            .Concat(_own.Values);
    }

    public List<InfectorOwn> GetOwn()
    {
        return _own.Values
            .Where(proto => proto.Look != null)
            .Select(proto => new InfectorOwn(proto.ID, proto.LocalizedName, proto.Line("look"), proto.Group, proto.Look!.Value))
            .ToList();
    }

    public HashSet<string> GetOff()
    {
        return new HashSet<string>(_off);
    }

    private void CheckBook()
    {
        if (_timing.RealTime < _nextBook)
            return;

        _nextBook = _timing.RealTime + BookStep;
        if (GetBookStamp() != _bookStamp)
            LoadBook();
    }

    private (DateTime Time, long Length)? GetBookStamp()
    {
        if (_resources.UserData.RootDir is not { } root)
            return null;

        var file = new FileInfo(Path.Combine(root, BookPath.ToRelativePath().ToString()));
        return file.Exists ? (file.LastWriteTimeUtc, file.Length) : null;
    }

    private void LoadBook()
    {
        _bookStamp = GetBookStamp();
        Dictionary<string, JsonElement> file;
        try
        {
            file = _resources.UserData.TryReadAllText(BookPath, out var json)
                ? JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json, BookJson) ?? new()
                : new();
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            Log.Error($"Свои болезни не прочитаны, остались прежние: {e.Message}");
            return;
        }

        _own.Clear();
        _off.Clear();
        foreach (var (id, element) in file)
        {
            if (_own.Count >= MaxOwn)
                break;

            try
            {
                if (element.Deserialize<OwnDisease>(BookJson) is { } written)
                    AddOwn(id, written);
            }
            catch (Exception e) when (e is JsonException or InvalidOperationException)
            {
                Log.Warning($"Болезнь {id} пропущена: {e.Message}");
            }
        }

        if (_own.Count + _off.Count > 0)
            Log.Info($"Свои болезни прочитаны из {BookPath}: {_own.Count}, выключено {_off.Count}");

        Rebind();
    }

    private void Rebind()
    {
        var query = EntityQueryEnumerator<TechnovoidDiseaseCarrierComponent>();
        var sick = new List<Entity<TechnovoidDiseaseCarrierComponent>>();
        while (query.MoveNext(out var uid, out var carrier))
        {
            if (carrier.Diseases.Count > 0)
                sick.Add((uid, carrier));
        }

        foreach (var ent in sick)
        {
            foreach (var disease in ent.Comp.Diseases.ToArray())
            {
                if (!TryGet(disease.Proto.ID, out var proto))
                {
                    Remove(ent, disease, false, true);
                    continue;
                }

                if (ReferenceEquals(proto, disease.Proto))
                    continue;

                if (ent.Comp.Embrace?.Disease == disease)
                    Release(ent, "release");

                disease.Proto = proto;
                disease.Kind = proto.Kind;
                disease.Symptoms = new List<DiseaseSymptom>(proto.Symptoms);
                disease.Next.Clear();
            }

            Refresh(ent);
        }
    }

    private void AddOwn(string id, OwnDisease written)
    {
        if (id.Length is 0 or > MaxIdLength || !id.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
        {
            Log.Warning($"Болезнь {id} пропущена: id только латиницей");
            return;
        }

        if (_prototypes.TryIndex<TechnovoidDiseasePrototype>(id, out var standard) && !standard.Adult)
        {
            Log.Warning($"Болезнь {id} пропущена: из программы меняются только болезни 18+");
            return;
        }

        if (written.Hidden)
        {
            _off.Add(id);
            return;
        }

        if (written.Group is not (DiseaseGroup.Charm or DiseaseGroup.Intimate or DiseaseGroup.Dark) || written.Kind == DiseaseKind.Cells)
        {
            Log.Warning($"Болезнь {id} пропущена: группа {written.Group}, тип {written.Kind} для 18+ не подходят");
            return;
        }

        var texts = new Dictionary<string, string>();
        Put(texts, "name", written.Name, 60);
        Put(texts, "look", written.Look, MaxAbout);
        Put(texts, "cure", written.Cure, MaxAbout);
        Put(texts, "sign", written.Sign, MaxText);
        Put(texts, "ampoule", written.Ampoule.About, MaxText);
        for (var i = 0; i < 4; i++)
            Put(texts, (i + 1).ToString(), written.Stages.ElementAtOrDefault(i), MaxText);

        if (!texts.ContainsKey("name") || !texts.ContainsKey("1"))
        {
            Log.Warning($"Болезнь {id} пропущена: нужны название и хотя бы первая стадия");
            return;
        }

        var dark = written.Group == DiseaseGroup.Dark;
        var look = new AmpouleLook(written.Ampoule.Fill, Paint(written.Ampoule.One), Paint(written.Ampoule.Two));
        var proto = TechnovoidDiseasePrototype.Make(id, look, texts);
        proto.Group = written.Group;
        proto.Kind = written.Kind;
        proto.Ways = written.Ways.ToHashSet();
        proto.Strain = standard?.Strain ?? StrainOf(id);
        proto.Hide = Math.Clamp(written.Hide, 0f, 60f);
        proto.All = Math.Clamp(written.All, proto.Hide + 1f, 180f);
        proto.Chance = Math.Clamp(written.Chance, 0f, 2f);
        proto.Weight = Math.Clamp(written.Weight, 0f, 3f);
        proto.Stay = written.Stay;
        proto.Cycle = written.Stay && written.Cycle;
        proto.Quiet = written.Quiet;
        proto.SleepHeals = written.SleepHeals;
        proto.ByVoice = written.ByVoice;
        proto.Courses = Math.Clamp(written.Courses, 1, 3);
        proto.Adult = true;
        proto.Dark = dark;
        proto.Ampoule = OwnAmpoule;
        foreach (var line in written.Symptoms.Take(MaxOwnSymptoms))
        {
            if (Build(id, line, dark) is not { } symptom)
            {
                Log.Warning($"Болезнь {id}: признак {line.Type} не понят, пропущен");
                continue;
            }

            symptom.From = (DiseaseStage) Math.Clamp(line.From, 1, 4);
            symptom.To = (DiseaseStage) Math.Clamp(line.To, (int) symptom.From, 4);
            symptom.Every = Math.Clamp(line.Every, symptom is EmbraceSymptom ? 120f : 5f, 1800f);
            symptom.Spread = Math.Clamp(line.Spread, 0f, 5f);
            if (line.Relief is { Length: > 0 } relief && _prototypes.HasIndex<ReagentPrototype>(relief))
                symptom.Relief = relief;

            proto.Bond |= symptom is BondSymptom;
            proto.Symptoms.Add(symptom);
        }

        _own[id] = proto;
    }

    private DiseaseSymptom? Build(string id, OwnSymptom line, bool dark)
    {
        var pick = line.Pick ?? string.Empty;
        switch (line.Type)
        {
            case "emote" when _prototypes.HasIndex<EmotePrototype>(pick):
                return new EmoteSymptom { Emote = pick };
            case "line":
                var lines = line.Texts.Select(text => Tidy(text, MaxText)).Where(text => text.Length > 0).Take(MaxLines).ToList();
                return lines.Count > 0 ? new LineSymptom { Texts = lines } : null;
            case "sound" when _prototypes.HasIndex<SoundCollectionPrototype>(pick):
                return new SoundSymptom { Sound = new SoundCollectionSpecifier(pick) };
            case "sound" when _prototypes.TryIndex<RpCustomSoundPrototype>(pick, out var sound):
                return new SoundSymptom { Sound = sound.Sound };
            case "heat":
                return new HeatSymptom { Target = Math.Clamp(line.Power, 30f, 41.5f) + 273.15f };
            case "harm" when _prototypes.HasIndex<DamageTypePrototype>(pick):
                var harm = new DamageSpecifier();
                harm.DamageDict[pick] = FixedPoint2.New(Math.Clamp(line.Power, 0.1f, 2f));
                return new HarmSymptom { Damage = harm };
            case "speed":
                return new SpeedSymptom { Speed = Math.Clamp(line.Power, 0.5f, 1.3f) };
            case "status" when Read<DiseaseStatus>(pick) is { } status:
                return new StatusSymptom { Status = status, Time = Math.Clamp(line.Time, 1f, 60f) };
            case "vomit":
                return new VomitSymptom();
            case "drop":
                return new DropSymptom();
            case "fall":
                return new FallSymptom { Time = Math.Clamp(line.Time, 1f, 6f) };
            case "sleep":
                return new SleepSymptom();
            case "hunger":
                return new NeedSymptom { Hunger = Math.Clamp(line.Power, 0f, 30f) };
            case "thirst":
                return new NeedSymptom { Thirst = Math.Clamp(line.Power, 0f, 30f) };
            case "vision" when Read<DiseaseVision>(pick) is { } vision:
                return new VisionSymptom { Vision = vision, Power = Math.Clamp(line.Power, 0.05f, 1.2f) };
            case "speech" when Read<DiseaseSpeech>(pick) is { } speech:
                return new SpeechSymptom { Speech = speech };
            case "pull" when Read<DiseasePull>(pick) is { } pull:
                return new PullSymptom { Pull = pull };
            case "lamp":
                return new LampSymptom();
            case "warmth":
                return new WarmthSymptom { Floor = Math.Clamp(line.Power, 1f, 85f) };
            case "keen":
                return new KeenSymptom();
            case "brittle":
                var frail = new DamageModifierSet();
                foreach (var type in FrailTypes)
                    frail.Coefficients[type] = Math.Clamp(line.Power, 1f, 1.5f);
                return new BrittleSymptom { Modifiers = frail };
            case "bond":
                return new BondSymptom();
            case "embrace" when dark && line.Scene is { } scene:
                return BuildScene(id, line, scene);
            default:
                return null;
        }
    }

    private static EmbraceSymptom? BuildScene(string id, OwnSymptom line, OwnScene scene)
    {
        var texts = new Dictionary<string, string>();
        var lines = scene.Lines.Select(text => Tidy(text, MaxText)).Where(text => text.Length > 0).Take(MaxLines).ToList();
        if (lines.Count == 0)
            return null;

        for (var i = 0; i < lines.Count; i++)
            texts[(i + 1).ToString()] = lines[i];

        Put(texts, "start", scene.Start, MaxText);
        Put(texts, "release", scene.Release, MaxText);
        Put(texts, "spent", scene.Spent, MaxText);
        Put(texts, "freed", scene.Freed, MaxText);
        var hold = Math.Clamp(scene.Hold, 4f, 30f);
        return new EmbraceSymptom
        {
            Scene = id,
            Texts = texts,
            Lines = lines.Count,
            Hold = hold,
            Longest = Math.Clamp(scene.Longest, hold, 60f),
            Beat = Math.Clamp(scene.Beat, 2.5f, 8f),
            Gain = Math.Clamp(line.Power, 0f, 25f),
            Thirst = Math.Clamp(scene.Thirst, 0f, 20f),
        };
    }

    private static T? Read<T>(string text) where T : struct, Enum
    {
        return Enum.TryParse<T>(text, true, out var value) && Enum.IsDefined(value) ? value : null;
    }

    private static int StrainOf(string id)
    {
        return 1000 + id.Aggregate(7, (sum, c) => (sum * 31 + c) % 8999);
    }

    private static Color Paint(string? hex)
    {
        return Color.TryFromHex(hex, out var color) ? color : Color.White;
    }

    private static void Put(Dictionary<string, string> texts, string part, string? text, int limit)
    {
        var tidy = Tidy(text, limit);
        if (tidy.Length > 0)
            texts[part] = tidy;
    }

    private static string Tidy(string? text, int limit)
    {
        var tidy = new StringBuilder();
        foreach (var c in text ?? string.Empty)
        {
            if (tidy.Length >= limit)
                break;

            tidy.Append(char.IsControl(c) ? ' ' : c is '[' or ']' or '\\' ? '/' : c);
        }

        return tidy.ToString().Trim();
    }

    private sealed class OwnDisease
    {
        public string? Name { get; set; }
        public DiseaseGroup Group { get; set; } = DiseaseGroup.Intimate;
        public DiseaseKind Kind { get; set; }
        public DiseaseWay[] Ways { get; set; } = [];
        public float Hide { get; set; } = 4f;
        public float All { get; set; } = 30f;
        public float Chance { get; set; } = 1f;
        public float Weight { get; set; }
        public bool Stay { get; set; }
        public bool Cycle { get; set; }
        public bool Quiet { get; set; }
        public bool SleepHeals { get; set; }
        public bool ByVoice { get; set; }
        public bool Hidden { get; set; }
        public int Courses { get; set; } = 1;
        public string[] Stages { get; set; } = [];
        public string? Look { get; set; }
        public string? Cure { get; set; }
        public string? Sign { get; set; }
        public OwnAmpouleLook Ampoule { get; set; } = new();
        public OwnSymptom[] Symptoms { get; set; } = [];
    }

    private sealed class OwnAmpouleLook
    {
        public AmpouleFill Fill { get; set; }
        public string? One { get; set; }
        public string? Two { get; set; }
        public string? About { get; set; }
    }

    private sealed class OwnSymptom
    {
        public string Type { get; set; } = string.Empty;
        public string? Pick { get; set; }
        public int From { get; set; } = 1;
        public int To { get; set; } = 4;
        public float Every { get; set; } = 60f;
        public float Power { get; set; } = 1f;
        public float Time { get; set; } = 8f;
        public float Spread { get; set; }
        public string? Relief { get; set; }
        public string[] Texts { get; set; } = [];
        public OwnScene? Scene { get; set; }
    }

    private sealed class OwnScene
    {
        public string? Start { get; set; }
        public string[] Lines { get; set; } = [];
        public string? Release { get; set; }
        public string? Spent { get; set; }
        public string? Freed { get; set; }
        public float Hold { get; set; } = 14f;
        public float Longest { get; set; } = 40f;
        public float Beat { get; set; } = 4f;
        public float Thirst { get; set; }
    }
}
