using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading.Tasks;
using StatsBots.Config;

namespace StatsBots.Core;

internal static class SeasonCurve
{
    // Tier floors and interpolation points are fixed for this ladder.
    private static readonly (int Raw, int Display)[] Points =
    {
        (0, 0), (60, 325), (225, 800), (315, 1100), (425, 1400),
        (490, 1750), (545, 2050), (590, 2450), (1000, 3600),
    };
    private static readonly SkillRatingConfig Rules = new()
    {
        MinimumShots = 100, MinimumEvents = 15, HalfLifeDays = 7, ConfidenceEvents = 40,
        AccuracyWeight = 0.35, KillShareWeight = 0.35, KillRateWeight = 0.30, KillRateReference = 6,
    };
    internal static SkillSample Decay(SkillSample sample, long elapsed)
        => SkillMath.Decay(sample, elapsed, Rules.HalfLifeSeconds);

    internal static SkillResult Evaluate(SkillSample sample)
    {
        SkillResult result = SkillMath.Evaluate(sample, Rules);
        return result with { Rating = Display(result.Rating) };
    }

    internal static int Display(int raw)
    {
        for (int i = 1; i < Points.Length; i++)
        {
            var (upper, upperDisplay) = Points[i];
            if (raw > upper) continue;
            var (lower, lowerDisplay) = Points[i - 1];
            return lowerDisplay + (Math.Max(lower, raw) - lower) * (upperDisplay - lowerDisplay) / (upper - lower);
        }
        return Points[Points.Length - 1].Display;
    }

    internal static string Tier(int displayed, bool chinese) => displayed switch
    {
        >= 2050 => chinese ? "大师" : "Master",
        >= 1750 => chinese ? "钻石" : "Diamond",
        >= 1400 => chinese ? "铂金" : "Platinum",
        >= 1100 => chinese ? "黄金" : "Gold",
        >= 800 => chinese ? "白银" : "Silver",
        _ => chinese ? "青铜" : "Bronze",
    };
}

[DataContract]
internal sealed class SeasonEntry
{
    [DataMember(IsRequired = true)] public string Name { get; set; } = "";
    [DataMember(IsRequired = true)] public long Updated { get; set; }
    [DataMember(IsRequired = true)] public SkillSample Sample { get; set; }
    public SkillSample At(long now) => SeasonCurve.Decay(Sample, now - Updated);
}

[DataContract]
internal sealed class SeasonData
{
    [DataMember(IsRequired = true)] public int Number { get; set; }
    [DataMember(IsRequired = true)] public Dictionary<string, SeasonEntry> Players { get; set; } = new();
}

[DataContract]
internal sealed class SeasonStanding
{
    [DataMember] public string UserId { get; set; } = "";
    [DataMember] public int Place { get; set; }
    [DataMember] public string Name { get; set; } = "";
    [DataMember] public int Rating { get; set; }
    [DataMember] public string Tier { get; set; } = "";
}

internal sealed class SeasonLadder
{
    private readonly string _path;
    private SeasonData _data;
    private bool _dirty;
    private Task? _writer;
    private SeasonStanding[]? _standings;
    private long _standingsAt;
    public int Number => _data.Number;

    public SeasonLadder(string directory, int number, long now)
    {
        Directory.CreateDirectory(directory);
        _path = Path.Combine(directory, "current.json");
        _data = new SeasonData { Number = number };
        if (File.Exists(_path))
        {
            using (var input = File.OpenRead(_path))
                _data = (SeasonData)Serializer(typeof(SeasonData)).ReadObject(input)!;
            if (_data == null || _data.Players == null || _data.Number < 1 || number < _data.Number)
                throw new InvalidDataException("Invalid warmup season state or season number moved backwards.");
            if (_data.Number == number)
            {
                if (File.Exists(Path.Combine(directory, $"season-{number}.json")))
                    throw new InvalidDataException($"Warmup season {number} has already closed.");
                return;
            }
            // If interrupted after archiving, finish opening the new season without overwriting its predecessor.
            string archive = Path.Combine(directory, $"season-{_data.Number}.json");
            if (!File.Exists(archive)) WriteAtomic(archive, Standings(now));
            _data = new SeasonData { Number = number };
            _standings = null;
        }
        _dirty = true;
        Save();
    }

    public SkillSample Sample(string id, long now)
        => _data.Players.TryGetValue(id, out SeasonEntry? player) ? player.At(now) : default;

    public void Record(string id, string name, SkillSample delta, long now)
    {
        // Replace entries so a writer can serialize its own dictionary snapshot off the game thread.
        _data.Players[id] = new SeasonEntry { Name = name, Updated = now, Sample = Sample(id, now).Add(delta) };
        _dirty = true;
        _standings = null;
    }

    public void Forget(string id)
    {
        if (!_data.Players.Remove(id)) return;
        _dirty = true;
        _standings = null;
    }

    public IReadOnlyList<SeasonStanding> Standings(long now)
    {
        if (_standings != null && now >= _standingsAt && now - _standingsAt < 30) return _standings;
        var ordered = _data.Players.Select(p => (p.Key, p.Value.Name, Score: SeasonCurve.Evaluate(p.Value.At(now))))
            .Where(p => p.Score.Ranked).OrderByDescending(p => p.Score.Rating).ThenBy(p => p.Key, StringComparer.Ordinal);
        var rows = new List<SeasonStanding>();
        foreach (var player in ordered)
        {
            int rating = player.Score.Rating;
            int place = rows.Count > 0 && rows[rows.Count - 1].Rating == rating ? rows[rows.Count - 1].Place : rows.Count + 1;
            rows.Add(new SeasonStanding { UserId = player.Key, Place = place, Name = player.Name, Rating = rating, Tier = SeasonCurve.Tier(rating, false) });
        }
        _standingsAt = now;
        return _standings = rows.ToArray();
    }

    public void Save(bool wait = true)
    {
        if (_writer != null)
        {
            if (!wait && !_writer.IsCompleted) return;
            try { _writer.GetAwaiter().GetResult(); }
            catch
            {
                _dirty = true;
                if (!wait) throw; // Report the failed write. The next flush retries the latest state.
            }
            finally { _writer = null; }
        }
        if (!_dirty) return;
        if (wait) WriteAtomic(_path, _data);
        else
        {
            var snapshot = new SeasonData { Number = Number, Players = new Dictionary<string, SeasonEntry>(_data.Players) };
            _writer = Task.Run(() => WriteAtomic(_path, snapshot));
        }
        _dirty = false;
    }

    private static DataContractJsonSerializer Serializer(Type type)
        => new(type, new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true, MaxItemsInObjectGraph = int.MaxValue });

    private static void WriteAtomic(string path, object value)
    {
        string temp = path + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            Serializer(value.GetType()).WriteObject(stream, value);
            stream.Flush(true);
        }
        if (File.Exists(path)) File.Replace(temp, path, null);
        else File.Move(temp, path);
    }
}
