using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>Versioned local settings and high-score storage for the shooting range.</summary>
public static class RangeSaveStore
{
    private const int CurrentVersion = 2;
    private static readonly string SavePath = Path.Combine(Application.persistentDataPath, "range-save.json");
    private static RangeSaveData cached;

    [Serializable]
    public sealed class RangeSaveData
    {
        public int version = CurrentVersion;
        public bool leftHandedMode;
        public bool seatedMode;
        public int turnMode = 1;
        public bool comfortVignette = true;
        public List<int> highScores = new List<int>();
    }

    public static RangeSaveData Load()
    {
        if (cached != null)
            return cached;

        cached = new RangeSaveData();
        if (!File.Exists(SavePath))
            return cached;

        try
        {
            RangeSaveData loaded = JsonUtility.FromJson<RangeSaveData>(File.ReadAllText(SavePath));
            if (loaded == null)
                return cached;

            int fileVersion = loaded.version;
            if (loaded.highScores == null)
                loaded.highScores = new List<int>();
            if (fileVersion < 2)
            {
                // Version 1 stored handedness, seated mode, and scores only.
                loaded.turnMode = 1;
                loaded.comfortVignette = true;
            }
            loaded.version = CurrentVersion;
            cached = loaded;
            if (fileVersion != CurrentVersion)
                Save();
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"Could not read saved range settings; defaults were loaded. {exception.Message}");
        }
        return cached;
    }

    public static void Save()
    {
        if (cached == null)
            cached = new RangeSaveData();
        cached.version = CurrentVersion;
        string json = JsonUtility.ToJson(cached, true);
        string directory = Path.GetDirectoryName(SavePath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);
        string temporaryPath = SavePath + ".tmp";
        File.WriteAllText(temporaryPath, json);
        if (File.Exists(SavePath))
            File.Delete(SavePath);
        File.Move(temporaryPath, SavePath);
    }

    public static void RecordHighScore(int score)
    {
        if (score <= 0)
            return;
        RangeSaveData data = Load();
        data.highScores.Add(score);
        data.highScores.Sort((a, b) => b.CompareTo(a));
        if (data.highScores.Count > 10)
            data.highScores.RemoveRange(10, data.highScores.Count - 10);
        Save();
    }
}
