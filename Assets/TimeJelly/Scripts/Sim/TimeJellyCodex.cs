using System;
using System.IO;
using UnityEngine;

namespace TimeJelly.Sim
{
    [Serializable]
    public struct LevelCodexEntry
    {
        public string levelId;
        public bool missUnlocked;
        public bool bellUnlocked;
        public bool paradoxUnlocked;
        public bool goldBellEarned;
        public int bestEdits;
        public float bestBellTime;

        public int UnlockedCount => (missUnlocked ? 1 : 0) + (bellUnlocked ? 1 : 0) + (paradoxUnlocked ? 1 : 0);
    }

    [Serializable]
    public sealed class TimeJellyCodexSaveData
    {
        public int schemaVersion = 2;
        public LevelCodexEntry[] entries;
    }

    /// <summary>
    /// 72-Ending Codex (24 levels x 3 reachable endings: Bell / Miss / Paradox) + Par Gold Bell tracker.
    /// Persists cleanly to local JSON with automatic corrupt-save fallback (never throws or crashes).
    /// </summary>
    public sealed class TimeJellyCodex
    {
        private const int CurrentSchemaVersion = 2;
        private const string SaveFileName = "timejelly_codex_v2.json";

        private readonly LevelCodexEntry[] _entries = new LevelCodexEntry[SimConstants.TotalLevelCount];

        public int TotalCapacity => SimConstants.TotalEndingCount; // 72
        public int TotalLevelCount => SimConstants.TotalLevelCount; // 24

        public int UnlockedEndingCount
        {
            get
            {
                int sum = 0;
                for (int i = 0; i < _entries.Length; ++i)
                    sum += _entries[i].UnlockedCount;
                return sum;
            }
        }

        public int GoldBellCount
        {
            get
            {
                int sum = 0;
                for (int i = 0; i < _entries.Length; ++i)
                    if (_entries[i].goldBellEarned) sum++;
                return sum;
            }
        }

        public TimeJellyCodex(LevelSpec[] levels = null)
        {
            ResetFresh(levels);
        }

        public static string DefaultSavePath => Path.Combine(Application.persistentDataPath, SaveFileName);

        public void ResetFresh(LevelSpec[] levels = null)
        {
            for (int i = 0; i < _entries.Length; ++i)
            {
                string id = (levels != null && i < levels.Length && levels[i] != null)
                    ? levels[i].levelId
                    : $"L{i + 1:D2}";
                _entries[i] = new LevelCodexEntry
                {
                    levelId = id,
                    missUnlocked = false,
                    bellUnlocked = false,
                    paradoxUnlocked = false,
                    goldBellEarned = false,
                    bestEdits = -1,
                    bestBellTime = -1f
                };
            }
        }

        public LevelCodexEntry GetEntry(int levelIndex)
        {
            if (levelIndex < 0 || levelIndex >= _entries.Length)
                return default;
            return _entries[levelIndex];
        }

        /// <summary>
        /// Records a newly observed ending for levelIndex; returns true if new progress was unlocked.
        /// </summary>
        public bool RecordEnding(int levelIndex, string levelId, EndingType ending, int editsUsed, int parEdits, float bellTime)
        {
            if (levelIndex < 0 || levelIndex >= _entries.Length || ending == EndingType.None)
                return false;

            LevelCodexEntry e = _entries[levelIndex];
            if (!string.IsNullOrEmpty(levelId))
                e.levelId = levelId;

            bool changed = false;
            switch (ending)
            {
                case EndingType.Miss:
                    if (!e.missUnlocked) { e.missUnlocked = true; changed = true; }
                    break;

                case EndingType.Bell:
                    if (!e.bellUnlocked) { e.bellUnlocked = true; changed = true; }
                    int effectiveEdits = Mathf.Max(1, editsUsed);
                    if (e.bestEdits < 0 || effectiveEdits < e.bestEdits)
                    {
                        e.bestEdits = effectiveEdits;
                        changed = true;
                    }
                    if (bellTime >= 0f && (e.bestBellTime < 0f || bellTime < e.bestBellTime))
                    {
                        e.bestBellTime = bellTime;
                        changed = true;
                    }
                    if (effectiveEdits <= Mathf.Max(1, parEdits) && !e.goldBellEarned)
                    {
                        e.goldBellEarned = true;
                        changed = true;
                    }
                    break;

                case EndingType.Paradox:
                    if (!e.paradoxUnlocked) { e.paradoxUnlocked = true; changed = true; }
                    break;
            }

            _entries[levelIndex] = e;
            return changed;
        }

        public bool SaveToFile(string path = null)
        {
            string targetPath = string.IsNullOrEmpty(path) ? DefaultSavePath : path;
            try
            {
                string dir = Path.GetDirectoryName(targetPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                var payload = new TimeJellyCodexSaveData
                {
                    schemaVersion = CurrentSchemaVersion,
                    entries = _entries
                };
                string json = JsonUtility.ToJson(payload, prettyPrint: true);
                string tmpPath = targetPath + ".tmp";
                File.WriteAllText(tmpPath, json);
                if (File.Exists(targetPath))
                    File.Delete(targetPath);
                File.Move(tmpPath, targetPath);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[TimeJellyCodex] Save skipped safely: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Loads Codex progress from local JSON. Automatically falls back to a clean fresh state
        /// if the file is missing, empty, truncated, or corrupted.
        /// </summary>
        public bool LoadFromFile(string path = null, LevelSpec[] levels = null)
        {
            string targetPath = string.IsNullOrEmpty(path) ? DefaultSavePath : path;
            ResetFresh(levels);

            if (!File.Exists(targetPath))
                return false;

            try
            {
                string json = File.ReadAllText(targetPath);
                if (string.IsNullOrWhiteSpace(json))
                    return false;

                TimeJellyCodexSaveData data = JsonUtility.FromJson<TimeJellyCodexSaveData>(json);
                if (data == null || data.schemaVersion != CurrentSchemaVersion || data.entries == null || data.entries.Length == 0)
                {
                    Debug.LogWarning("[TimeJellyCodex] Invalid or outdated save schema; falling back cleanly to fresh Codex.");
                    ResetFresh(levels);
                    return false;
                }

                int count = Mathf.Min(data.entries.Length, _entries.Length);
                for (int i = 0; i < count; ++i)
                {
                    LevelCodexEntry loaded = data.entries[i];
                    if (string.IsNullOrEmpty(loaded.levelId))
                        loaded.levelId = _entries[i].levelId;
                    _entries[i] = loaded;
                }
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[TimeJellyCodex] Corrupt save detected ({ex.Message}); falling back cleanly to fresh Codex.");
                ResetFresh(levels);
                return false;
            }
        }
    }
}
