using IPA;
using IPALogger = IPA.Logging.Logger;
using CountersPlus.Counters.Interfaces;
using TMPro;
using BS_Utils.Gameplay;
using Zenject;
using System;
using System.Globalization;
using System.Net;
using UnityEngine;
using System.Threading;
using System.Threading.Tasks;
using IPA.Utilities.Async;
using IPA.Config.Stores;
using System.Web;
using System.Runtime.CompilerServices;
using Newtonsoft.Json;
#if LEGATO_EARLY_STANDARD_MAPS
using GameplayCoreSceneSetupData = MainGameSceneSetupData;
using BeatmapDifficulty = LevelDifficulty;
#endif

[assembly: InternalsVisibleTo(GeneratedStore.AssemblyVisibilityTarget)]
namespace BetterMissCounter
{
    [Plugin(RuntimeOptions.SingleStartInit)]
    public class Plugin
    {
        internal static Plugin Instance { get; private set; }
        internal static IPALogger Log { get; private set; }

        [Init]
        public Plugin(IPALogger logger, IPA.Config.Config config)
        {
            Instance = this;
            Log = logger;
            TestConfig.Instance = config.Generated<TestConfig>();
        }

        [OnStart]
        public void OnApplicationStart()
        {

        }

        [OnExit]
        public void OnApplicationQuit()
        {

        }
    }

    class TestConfig
    {
        public static TestConfig Instance { get; set; }
        public virtual string TopText { get; set; } = "Misses";
        public virtual Color TopColor { get; set; } = Color.white;
        public virtual string BottomText { get; set; } = "PB: ";
        public virtual Color BottomColor { get; set; } = Color.white;
        public virtual Color LessColor { get; set; } = Color.white;
        public virtual Color EqualColor { get; set; } = Color.yellow;
        public virtual Color MoreColor { get; set; } = Color.red;
        public virtual bool UseScoreSaber { get; set; } = true;
        public virtual bool UseBeatLeader { get; set; } = true;
    }

    class TestUIHost
    {

        public string TopText { get => TestConfig.Instance.TopText; set => TestConfig.Instance.TopText = value; }
        public Color TopColor { get => TestConfig.Instance.TopColor; set => TestConfig.Instance.TopColor = value; }
        public string BottomText { get => TestConfig.Instance.BottomText; set => TestConfig.Instance.BottomText = value; }
        public Color BottomColor { get => TestConfig.Instance.BottomColor; set => TestConfig.Instance.BottomColor = value; }
        public Color LessColor { get => TestConfig.Instance.LessColor; set => TestConfig.Instance.LessColor = value; }
        public Color EqualColor { get => TestConfig.Instance.EqualColor; set => TestConfig.Instance.EqualColor = value; }
        public Color MoreColor { get => TestConfig.Instance.MoreColor; set => TestConfig.Instance.MoreColor = value; }
        public bool UseScoreSaber { get => TestConfig.Instance.UseScoreSaber; set => TestConfig.Instance.UseScoreSaber = value; }
        public bool UseBeatLeader { get => TestConfig.Instance.UseBeatLeader; set => TestConfig.Instance.UseBeatLeader = value; }
    }

    public class CustomCounter : CountersPlus.Counters.Custom.BasicCustomCounter, INoteEventHandler
    {
        TMP_Text missText;
        TMP_Text bottomText;
        int missCount = 0;
        int PBMissCount = -1;

        [Inject] private GameplayCoreSceneSetupData data { get; set; }
        private volatile bool destroyed;

        int difficultyRank;
        string difficulty;
        string levelHash;
        string characteristic;
        string userID;
        string userName;

        public override void CounterInit()
        {

            TMP_Text topText = CanvasUtility.CreateTextFromSettings(Settings);
            missText = CanvasUtility.CreateTextFromSettings(Settings, new Vector3(0, -0.35f, 0));
            bottomText = CanvasUtility.CreateTextFromSettings(Settings, new Vector3(0, -0.65f, 0));

            topText.fontSize = 3f;
            topText.text = TestConfig.Instance.TopText;
            topText.color = TestConfig.Instance.TopColor;
            missText.fontSize = 4f;
            missText.text = "0";
            missText.color = Color.white;
            bottomText.fontSize = 2f;
            bottomText.color = TestConfig.Instance.BottomColor;

#if LEGATO_EARLY_STANDARD_MAPS
            IStandardLevelDifficultyBeatmap beatmap = data.difficultyLevel;
            var collections = Type.GetType("SongCore.Collections, SongCore", false);
            var getHash = collections?.GetMethod("GetCustomLevelHash", new[] { typeof(string) });
            levelHash = getHash?.Invoke(null, new object[] { beatmap.level.levelID }) as string;
            if (!string.IsNullOrEmpty(levelHash))
            {
                difficultyRank = GetDifficultyRank(beatmap.difficulty);
                difficulty = beatmap.difficulty.ToString();
                characteristic = data.gameplayMode switch
                {
                    GameplayMode.SoloOneSaber => "OneSaber",
                    GameplayMode.SoloNoArrows => "NoArrows",
                    _ => "Standard"
                };
                _ = LoadPersonalBestsAsync();
            }
#else
            BeatmapKey beatmapKey = Legato.Gameplay.GameplaySceneAccess.Key(data);
            BeatmapLevel beatmap = Legato.Gameplay.GameplaySceneAccess.Level(data);

            if (beatmap.levelID.IndexOf("custom_level_") != -1) {
                difficultyRank = GetDifficultyRank(beatmapKey.difficulty);
                difficulty = beatmapKey.difficulty.SerializedName();
                characteristic = Legato.BeatmapKeyExtensions.CharacteristicSerializedName(beatmapKey);
                levelHash = beatmap.levelID.Substring(13);
                _ = LoadPersonalBestsAsync();
            }
#endif
        }

        private async Task LoadPersonalBestsAsync()
        {
            try
            {
                var user = await GetUserInfo.GetUserAsync();
                if (destroyed || user == null) return;
#if LEGATO_BEFORE_MULTIPLAYER
                userID = user.userId;
#else
                userID = user.platformUserId;
#endif
                userName = user.userName;
                if (TestConfig.Instance.UseScoreSaber)
                {
                    Thread t = new Thread(new ThreadStart(ScoreSaberThread)) { IsBackground = true };
                    t.Start();
                }
                if (TestConfig.Instance.UseBeatLeader)
                {
                    Thread t = new Thread(new ThreadStart(BeatLeaderThread)) { IsBackground = true };
                    t.Start();
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.Error($"Unable to load personal-best user information: {ex}");
            }
        }

        static int GetDifficultyRank(BeatmapDifficulty difficulty)
        {
            switch (difficulty)
            {
                case BeatmapDifficulty.Easy:
                    return 1;
                case BeatmapDifficulty.Normal:
                    return 3;
                case BeatmapDifficulty.Hard:
                    return 5;
                case BeatmapDifficulty.Expert:
                    return 7;
                case BeatmapDifficulty.ExpertPlus:
                    return 9;
                default:
                    return 0;
            }
        }

        private sealed class StrictCountConverter : JsonConverter
        {
            public override bool CanConvert(Type objectType) => objectType == typeof(int?);
            public override bool CanWrite => false;

            public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer)
            {
                if (reader.TokenType == JsonToken.Null) return null;
                if (reader.TokenType != JsonToken.Integer ||
                    !int.TryParse(Convert.ToString(reader.Value, CultureInfo.InvariantCulture), NumberStyles.AllowLeadingSign,
                        CultureInfo.InvariantCulture, out int value) || value < 0)
                    throw new JsonSerializationException("Expected a nonnegative 32-bit integer at " + reader.Path + ".");
                return value;
            }

            public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
                => throw new NotSupportedException();
        }

        private class MissCounts
        {
            [JsonProperty("missedNotes"), JsonConverter(typeof(StrictCountConverter))]
            public int? MissedNotes { get; set; }

            [JsonProperty("badCuts"), JsonConverter(typeof(StrictCountConverter))]
            public int? BadCuts { get; set; }
        }

        private sealed class ScoreSaberPlayer
        {
            [JsonProperty("id")]
            public string Id { get; set; }
        }

        private sealed class ScoreSaberScore : MissCounts
        {
            [JsonProperty("leaderboardPlayerInfo")]
            public ScoreSaberPlayer Player { get; set; }
        }

        private sealed class ScoreSaberMetadata
        {
            [JsonProperty("total"), JsonConverter(typeof(StrictCountConverter))]
            public int? Total { get; set; }

            [JsonProperty("itemsPerPage"), JsonConverter(typeof(StrictCountConverter))]
            public int? ItemsPerPage { get; set; }
        }

        private sealed class ScoreSaberResponse
        {
            [JsonProperty("scores")]
            public ScoreSaberScore[] Scores { get; set; }

            [JsonProperty("metadata")]
            public ScoreSaberMetadata Metadata { get; set; }
        }

        private static int GetTotalMisses(MissCounts score)
        {
            if (score == null || !score.MissedNotes.HasValue || !score.BadCuts.HasValue)
                throw new JsonSerializationException("Personal-best response is missing missedNotes or badCuts.");
            return checked(score.MissedNotes.Value + score.BadCuts.Value);
        }

        private void ReportProviderFailure(string provider, Exception exception)
        {
            if (exception is WebException webException)
            {
                using (WebResponse response = webException.Response)
                {
                    if (destroyed) return;
                    var httpResponse = response as HttpWebResponse;
                    if (httpResponse?.StatusCode == HttpStatusCode.NotFound)
                    {
                        Plugin.Log.Debug(provider + " has no personal-best score for this request (HTTP 404).");
                        return;
                    }
                    string status = httpResponse == null ? string.Empty : "; HTTP " + (int)httpResponse.StatusCode;
                    Plugin.Log.Warn(provider + " personal-best request failed: " + webException.Status + status + ".");
                }
                return;
            }

            if (!destroyed)
                Plugin.Log.Warn(provider + " personal-best response could not be read: " + exception.Message);
        }

        public void ScoreSaberThread()
        {
            try
            {
                using (WebClient client = new WebClient())
                {
                    int lastPage = int.MaxValue;
                    for (int page = 1; !destroyed; page++)
                    {
                        string res = client.DownloadString("https://scoresaber.com/api/leaderboard/by-hash/" + levelHash + "/scores?page=" + page + "&difficulty=" + difficultyRank + "&gameMode=Solo" + characteristic + "&search=" + HttpUtility.UrlEncode(userName));
                        var response = JsonConvert.DeserializeObject<ScoreSaberResponse>(res);
                        if (response?.Scores == null)
                            throw new JsonSerializationException("ScoreSaber response is missing its scores array.");
                        if (response.Scores.Length == 0) return;

                        foreach (var score in response.Scores)
                        {
                            if (string.IsNullOrEmpty(score?.Player?.Id))
                                throw new JsonSerializationException("ScoreSaber score is missing leaderboardPlayerInfo.id.");
                            if (score.Player.Id == userID)
                            {
                                PublishPersonalBest(GetTotalMisses(score));
                                return;
                            }
                        }

                        var metadata = response.Metadata;
                        if (metadata == null || !metadata.Total.HasValue || !metadata.ItemsPerPage.HasValue ||
                            metadata.ItemsPerPage.Value == 0 || metadata.Total.Value == 0)
                            throw new JsonSerializationException("ScoreSaber response has invalid pagination metadata.");
                        int pageCount = (metadata.Total.Value - 1) / metadata.ItemsPerPage.Value + 1;
                        lastPage = Math.Min(lastPage, pageCount);
                        if (page >= lastPage) return;
                    }
                }
            }
            catch (Exception exception) { ReportProviderFailure("ScoreSaber", exception); }
        }

        public void BeatLeaderThread()
        {
            try
            {
                if (destroyed) return;
                using (WebClient client = new WebClient())
                {
                    string res = client.DownloadString("https://api.beatleader.xyz/score/" + userID + "/" + levelHash + "/" + difficulty + "/" + characteristic);
                    PublishPersonalBest(GetTotalMisses(JsonConvert.DeserializeObject<MissCounts>(res)));
                }
            }
            catch (Exception exception) { ReportProviderFailure("BeatLeader", exception); }
        }

        public override void CounterDestroy()
        {
            destroyed = true;
        }

        private void PublishPersonalBest(int totalMisses)
        {
            UnityMainThreadTaskScheduler.Factory.StartNew(() =>
            {
                if (destroyed || !bottomText) return;
                if (PBMissCount == -1 || totalMisses < PBMissCount)
                {
                    PBMissCount = totalMisses;
                    bottomText.text = TestConfig.Instance.BottomText + PBMissCount;
                    UpdateCount();
                }
            });
        }

        public void OnNoteCut(NoteData data, NoteCutInfo info)
        {
            if (!info.allIsOK && CountsTowardMissTotal(data)) UpdateCount(1);
        }

        public void OnNoteMiss(NoteData data)
        {
            if (CountsTowardMissTotal(data)) UpdateCount(1);
        }

        private static bool CountsTowardMissTotal(NoteData data) =>
#if LEGATO_EARLY_STANDARD_MAPS
            data.noteType is NoteType.NoteA or NoteType.NoteB;
#elif LEGATO_BEFORE_MULTIPLAYER
            Legato.Gameplay.NoteScoring.Kind(data) == Legato.Gameplay.NoteScoringKind.Normal;
#else
            data.colorType != ColorType.None;
#endif

        public void UpdateCount(int add = 0)
        {
            missCount += add;
            missText.text = ""+missCount;
            if (missCount == 0)
            {
                missText.color = Color.white;
            }
            else if (PBMissCount > -1)
            {
                missText.color = missCount < PBMissCount ? TestConfig.Instance.LessColor :
                    missCount == PBMissCount ? TestConfig.Instance.EqualColor : TestConfig.Instance.MoreColor;
            }
            else
            {
                missText.color = TestConfig.Instance.LessColor;
            }
        }

    }
}
