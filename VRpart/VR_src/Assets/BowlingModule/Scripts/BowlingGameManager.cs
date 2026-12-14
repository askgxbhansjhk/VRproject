using System;
using UnityEngine;

public class BowlingGameManager : MonoBehaviour
{
    public const int RoundCount = 8;
    public const int PinsPerRound = 10;

    private readonly int[,] shotScores = new int[RoundCount, 2];
    private readonly bool[,] startedShots = new bool[RoundCount, 2];
    private readonly float?[,] actionScores = new float?[RoundCount, 2];
    private bool shotInProgress;
    private AudioSource feedbackSource;
    private AudioSource crashSource;
    private AudioClip menuConfirmClip;
    private AudioClip heavyPinCrash;
    private AudioClip lightPinCrash;
    private AudioClip spareClip;
    private AudioClip strikeCelebrationClip;

    public BowlingLane ActiveLane { get; private set; }

    public void SelectLane(BowlingLane lane)
    {
        if (!IsGameActive) ActiveLane = lane;
    }

    public Guid GameId { get; private set; }

    // The caller captures GameId, CurrentRound and CurrentShot when this shot starts.
    // Submit on Unity's main thread. A delayed result for a previous game is ignored.
    public bool TrySetActionScore(Guid gameId, int round, int shot, float value)
    {
        if (gameId == Guid.Empty || gameId != GameId || round < 1 || round > RoundCount ||
            shot < 1 || shot > 2 || !startedShots[round - 1, shot - 1] ||
            float.IsNaN(value) || float.IsInfinity(value) || value < 0f || value > 100f)
            return false;

        actionScores[round - 1, shot - 1] = value;
        ActionScoresChanged?.Invoke();
        return true;
    }

    public float? GetActionScore(int round, int shot) => actionScores[round - 1, shot - 1];

    public float? GetAverageActionScore()
    {
        float total = 0f;
        int count = 0;
        foreach (float? score in actionScores)
        {
            if (!score.HasValue) continue;
            total += score.Value;
            count++;
        }

        return count > 0 ? (float?)(total / count) : null;
    }

    public int CurrentRound { get; private set; } = 1;
    public int CurrentShot { get; private set; } = 1;
    public int TotalScore { get; private set; }
    public bool IsGameActive { get; private set; }
    public bool CanBeginShot => IsGameActive && !shotInProgress;

    public event Action GameStarted;
    public event Action ShotStarted;
    public event Action<int, int, int> ShotScored;
    public event Action GameEnded;
    public event Action ActionScoresChanged;

    private void Awake()
    {
        menuConfirmClip = Resources.Load<AudioClip>("BowlingFeedback/MenuConfirm");
        heavyPinCrash = Resources.Load<AudioClip>("BowlingFeedback/03_Pins_Crash");
        lightPinCrash = Resources.Load<AudioClip>("BowlingFeedback/03b_Pins_Crash_Light");
        spareClip = Resources.Load<AudioClip>("BowlingFeedback/04_Spare");
        strikeCelebrationClip = Resources.Load<AudioClip>("BowlingFeedback/05_Strike");

        feedbackSource = gameObject.AddComponent<AudioSource>();
        feedbackSource.playOnAwake = false;
        feedbackSource.spatialBlend = 0f;

        crashSource = CreateCrashSource();
    }

    private AudioSource CreateCrashSource()
    {
        // 球瓶在球道尽头，PlayClipAtPoint 默认的对数衰减会把声音压得几乎听不见，
        // 这里单独用线性衰减的 3D 声源播放撞击声。
        var crashObject = new GameObject("PinCrashAudio");
        crashObject.transform.SetParent(transform, false);
        AudioSource source = crashObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.dopplerLevel = 0f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 2f;
        source.maxDistance = 35f;
        return source;
    }

    public void StartGame()
    {
        Array.Clear(shotScores, 0, shotScores.Length);
        Array.Clear(startedShots, 0, startedShots.Length);
        Array.Clear(actionScores, 0, actionScores.Length);
        GameId = Guid.NewGuid();
        CurrentRound = 1;
        CurrentShot = 1;
        TotalScore = 0;
        shotInProgress = false;
        IsGameActive = true;
        PlayFeedback(menuConfirmClip, 0.7f);
        GameStarted?.Invoke();
    }

    public bool TryBeginShot()
    {
        if (!CanBeginShot)
        {
            return false;
        }

        shotInProgress = true;
        startedShots[CurrentRound - 1, CurrentShot - 1] = true;
        ShotStarted?.Invoke();
        return true;
    }

    public void RecordShot(int knockedPins)
    {
        if (!IsGameActive || !shotInProgress)
        {
            return;
        }

        shotInProgress = false;

        int round = CurrentRound;
        int shot = CurrentShot;
        shotScores[round - 1, shot - 1] = knockedPins;
        TotalScore += knockedPins;

        bool isStrike = shot == 1 && knockedPins == PinsPerRound;
        bool roundFinished = shot == 2 || isStrike;
        bool gameFinished = roundFinished && round == RoundCount;

        if (!roundFinished)
        {
            CurrentShot = 2;
        }
        else if (!gameFinished)
        {
            CurrentRound++;
            CurrentShot = 1;
        }

        // 分数确认后只播一次，即使本球同时结束整局也能听到。
        if (isStrike)
        {
            PlayFeedback(strikeCelebrationClip, 0.42f);
        }
        else if (shot == 2 && knockedPins > 0 && GetRoundScore(round) == PinsPerRound)
        {
            PlayFeedback(spareClip, 0.7f);
        }

        ShotScored?.Invoke(round, shot, knockedPins);

        if (gameFinished)
        {
            EndGame();
        }
    }

    public void EndGame()
    {
        if (!IsGameActive)
        {
            return;
        }

        IsGameActive = false;
        shotInProgress = false;
        GameEnded?.Invoke();
    }

    public void PlayPinCrash(Vector3 position, int standingPins)
    {
        AudioClip clip = standingPins <= 3 ? lightPinCrash : heavyPinCrash;
        if (clip != null && crashSource != null)
        {
            crashSource.transform.position = position;
            crashSource.PlayOneShot(clip, 1f);
        }
    }

    private void PlayFeedback(AudioClip clip, float volume)
    {
        if (clip != null && feedbackSource != null)
        {
            feedbackSource.PlayOneShot(clip, volume);
        }
    }

    public int GetShotScore(int round, int shot)
    {
        return shotScores[round - 1, shot - 1];
    }

    public int GetRoundScore(int round)
    {
        return GetShotScore(round, 1) + GetShotScore(round, 2);
    }
}
