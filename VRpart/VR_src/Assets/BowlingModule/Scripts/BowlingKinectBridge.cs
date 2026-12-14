using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using Valve.Newtonsoft.Json;
using Windows.Kinect;

internal sealed class BowlingKinectBridge : MonoBehaviour
{
    private const int JointCount = 25;
    private static readonly JsonSerializerSettings JsonSettings =
        new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore };

    private sealed class Attempt
    {
        public Guid Id = Guid.NewGuid();
        public Guid GameId;
        public int Lane;
        public int Round;
        public int Shot;
        public Rigidbody Ball;
        public ulong TrackingId;
        public int Frames;
    }

    private sealed class Message
    {
        public string Class;
        public Guid attemptId;
        public Guid gameId;
        public int lane;
        public int round;
        public int shot;
        public double timeMs;
        public double? sensorTimeMs;
        public string trackingId;
        public int? frameIndex;
        public int? frameCount;
        public byte[] Data;
        public int[] trackingStates;
    }

    private sealed class ScoreMessage
    {
        [JsonProperty(Required = Required.Always)] public string Class;
        [JsonProperty(Required = Required.Always)] public Guid attemptId;
        public float? score;
    }

    private readonly Dictionary<Guid, Attempt> pending = new Dictionary<Guid, Attempt>();
    private BowlingGameManager manager;
    private BowlingScoreTransport transport;
    private KinectSensor sensor;
    private BodyFrameReader reader;
    private Body[] bodies;
    private bool ownsSensor;
    private bool warnedAboutSensor;
    private bool kinectRuntimeUnavailable;
    private bool warnedAboutNetwork;
    private double nextSensorCheck;
    private Attempt active;

    public void Configure(BowlingGameManager game)
    {
        manager = game;
        manager.GameStarted += OnGameStarted;

        string host = Environment.GetEnvironmentVariable("BOWLING_SCORE_HOST");
        transport = new BowlingScoreTransport(string.IsNullOrWhiteSpace(host) ? "127.0.0.1" : host.Trim(),
            ConfiguredPort("BOWLING_SCORE_SEND_PORT", 14850), ConfiguredPort("BOWLING_SCORE_RESULT_PORT", 14849));
    }

    public void BeginGrab(BowlingLane lane, Rigidbody ball)
    {
        if (manager == null || !manager.IsGameActive || manager.ActiveLane != lane || ball == null) return;
        CancelActive();
        active = new Attempt
        {
            GameId = manager.GameId,
            Lane = lane.Number,
            Round = manager.CurrentRound,
            Shot = manager.CurrentShot,
            Ball = ball
        };
        Send(NewMessage("grab_ball", active));
    }

    public void EndAtRelease(Rigidbody ball)
    {
        if (active == null || active.Ball != ball) return;
        var attempt = active;
        active = null;
        pending[attempt.Id] = attempt;
        var message = NewMessage("action_end", attempt);
        message.frameCount = attempt.Frames;
        Send(message);
    }

    public void CancelGrab(Rigidbody ball)
    {
        if (active != null && active.Ball == ball) CancelActive();
    }

    private void OnGameStarted()
    {
        CancelActive();
        pending.Clear();
        nextSensorCheck = 0;
    }

    private void CancelActive()
    {
        if (active == null) return;
        var attempt = active;
        active = null;
        Send(NewMessage("cancel_attempt", attempt));
    }

    private void Update()
    {
        if (transport == null) return;
        while (transport.TryReceive(out string result)) AcceptResult(result);
        if (transport.TakeSendFailure() && !warnedAboutNetwork)
        {
            warnedAboutNetwork = true;
            Debug.LogWarning("[Bowling Kinect] 无法把骨架或投球事件发送给 Python 评分端。", this);
        }

        if (kinectRuntimeUnavailable || (!manager.IsGameActive && active == null)) return;
        if (reader == null)
        {
            if (Time.realtimeSinceStartupAsDouble < nextSensorCheck) return;
            nextSensorCheck = Time.realtimeSinceStartupAsDouble + 2d;
            TryOpenKinect();
        }

        if (reader == null || active == null) return;
        try
        {
            using (var frame = reader.AcquireLatestFrame())
            {
                if (frame == null) return;
                frame.GetAndRefreshBodyData(bodies);
                Body body = FindTrackedBody(active);
                if (body != null) SendFrame(body, frame.RelativeTime.TotalMilliseconds);
            }
        }
        catch (Exception error)
        {
            if (error is DllNotFoundException || error is BadImageFormatException || error is EntryPointNotFoundException)
                kinectRuntimeUnavailable = true;
            WarnSensor(error.Message);
            CloseKinect();
        }
    }

    private void TryOpenKinect()
    {
        try
        {
            sensor = KinectSensor.GetDefault();
            if (sensor == null)
            {
                WarnSensor("未检测到 Kinect");
                return;
            }

            ownsSensor = !sensor.IsOpen;
            if (ownsSensor) sensor.Open();
            bodies = new Body[sensor.BodyFrameSource.BodyCount];
            reader = sensor.BodyFrameSource.OpenReader();
        }
        catch (Exception error)
        {
            if (error is DllNotFoundException || error is BadImageFormatException || error is EntryPointNotFoundException)
                kinectRuntimeUnavailable = true;
            WarnSensor(error.Message);
            CloseKinect();
        }
    }

    private Body FindTrackedBody(Attempt attempt)
    {
        Body selected = null;
        float bestDistance = float.PositiveInfinity;
        foreach (var body in bodies)
        {
            if (body == null || !body.IsTracked) continue;
            if (attempt.TrackingId != 0)
            {
                if (body.TrackingId == attempt.TrackingId) return body;
                continue;
            }

            var position = body.Joints[JointType.SpineMid].Position;
            if (position.Z > 0f && position.Z < bestDistance)
            {
                selected = body;
                bestDistance = position.Z;
            }
        }

        if (selected != null) attempt.TrackingId = selected.TrackingId;
        return selected;
    }

    private void SendFrame(Body body, double sensorTimeMs)
    {
        var positions = body.Joints;
        var orientations = body.JointOrientations;
        var values = new float[JointCount * 7];
        var states = new int[JointCount];
        for (int i = 0; i < JointCount; i++)
        {
            var joint = (JointType)i;
            var point = positions[joint];
            var rotation = orientations[joint].Orientation;
            int p = i * 3;
            int r = JointCount * 3 + i * 4;
            values[p] = point.Position.X;
            values[p + 1] = point.Position.Y;
            values[p + 2] = point.Position.Z;
            values[r] = rotation.X;
            values[r + 1] = rotation.Y;
            values[r + 2] = rotation.Z;
            values[r + 3] = rotation.W;
            states[i] = (int)point.TrackingState;
        }

        // Same binary layout as the RULA Kinect message: positions followed by orientations.
        var bytes = new byte[values.Length * sizeof(float)];
        Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
        var message = NewMessage("kinect", active);
        message.Data = bytes;
        message.sensorTimeMs = sensorTimeMs;
        message.trackingId = body.TrackingId.ToString(CultureInfo.InvariantCulture);
        message.frameIndex = active.Frames++;
        message.trackingStates = states;
        Send(message, true);
    }

    private static Message NewMessage(string kind, Attempt attempt) => new Message
    {
        Class = kind,
        attemptId = attempt.Id,
        gameId = attempt.GameId,
        lane = attempt.Lane,
        round = attempt.Round,
        shot = attempt.Shot,
        timeMs = Time.realtimeSinceStartupAsDouble * 1000d
    };

    private void Send(Message message, bool frame = false)
    {
        transport?.Send(JsonConvert.SerializeObject(message, Formatting.None, JsonSettings), frame);
    }

    private void AcceptResult(string json)
    {
        ScoreMessage message;
        try
        {
            message = JsonConvert.DeserializeObject<ScoreMessage>(json);
        }
        catch (JsonException)
        {
            return;
        }

        if (message == null || !pending.TryGetValue(message.attemptId, out var attempt)) return;
        if (message.Class == "action_unavailable")
        {
            pending.Remove(message.attemptId);
            return;
        }

        if (message.Class == "action_score" && message.score.HasValue &&
            manager.TrySetActionScore(attempt.GameId, attempt.Round, attempt.Shot, message.score.Value))
            pending.Remove(message.attemptId);
    }

    private void WarnSensor(string reason)
    {
        if (warnedAboutSensor) return;
        warnedAboutSensor = true;
        Debug.LogWarning("[Bowling Kinect] 暂无骨架数据。 " + reason, this);
    }

    private void CloseKinect()
    {
        try { reader?.Dispose(); }
        catch (Exception error) { WarnSensor(error.Message); }
        finally { reader = null; }

        try { if (ownsSensor && sensor != null && sensor.IsOpen) sensor.Close(); }
        catch (Exception error) { WarnSensor(error.Message); }
        finally { ownsSensor = false; sensor = null; }
    }

    private static int ConfiguredPort(string key, int fallback) =>
        int.TryParse(Environment.GetEnvironmentVariable(key), out int port) && port > 0 && port <= 65535 ? port : fallback;

    private void OnDestroy()
    {
        if (manager != null) manager.GameStarted -= OnGameStarted;
        transport?.Dispose();
        CloseKinect();
    }
}
