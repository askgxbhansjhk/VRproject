using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class BowlingLane : MonoBehaviour
{
    public Rigidbody[] Pins { get; private set; }
    public BowlingBallRack Rack { get; private set; }
    public Vector3 LaunchPosition { get; private set; }
    public int Number { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        SceneManager.sceneLoaded -= SetUpScene;
        SceneManager.sceneLoaded += SetUpScene;
    }

    private static void SetUpScene(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "BowlingHall") return;
        var roots = scene.GetRootGameObjects();
        var geometry = roots.FirstOrDefault(root => root.name == "Four Lane Physics");
        var racks = roots.FirstOrDefault(root => root.name == "Replacement Lane Racks");
        var ui = roots.SelectMany(root => root.GetComponentsInChildren<BowlingUIState>(true)).FirstOrDefault();
        var score = roots.SelectMany(root => root.GetComponentsInChildren<BowlingScore>(true)).FirstOrDefault();
        var original = roots.SelectMany(root => root.GetComponentsInChildren<BowlingThrowable>(true)).FirstOrDefault();
        if (!geometry || !racks || !ui || !score || !original) return;

        var lanes = Enumerable.Range(1, 4)
            .Select(number => geometry.transform.Find($"Lane {number} Physics")).ToArray();
        var rackModels = Enumerable.Range(1, 4)
            .Select(number => racks.transform.Find($"Empty rack {number}")).ToArray();
        if (lanes.Any(lane => !lane) || rackModels.Any(rack => !rack)) return;
        var legacyPins = roots.SelectMany(root => root.GetComponentsInChildren<Rigidbody>())
            .Where(pin => pin.CompareTag("Pin")).ToArray();
        var pinsByLane = lanes.Select((lane, index) =>
            index == 0 ? legacyPins : lane.GetComponentsInChildren<Rigidbody>()).ToArray();
        var rackBalls = racks.GetComponentsInChildren<Rigidbody>();
        var ballsByRack = rackModels.Select(rack => rackBalls
            .Where(ball => Mathf.Abs(ball.position.x - rack.position.x) < .6f).ToArray()).ToArray();
        if (pinsByLane.Any(pins => pins.Length != BowlingGameManager.PinsPerRound) ||
            ballsByRack.Any(balls => balls.Length == 0))
        {
            Debug.LogError("[Bowling] 球道初始化失败，请检查球瓶和球架。");
            return;
        }

        var manager = score.GetComponent<BowlingGameManager>();
        if (!manager) manager = score.gameObject.AddComponent<BowlingGameManager>();
        ui.EnableLaneMode();
        var kinectBridge = manager.gameObject.AddComponent<BowlingKinectBridge>();
        kinectBridge.Configure(manager);

        for (int index = 0; index < lanes.Length; index++)
        {
            var lane = lanes[index].gameObject.AddComponent<BowlingLane>();
            lane.Number = index + 1;
            lane.Pins = pinsByLane[index];
            var bed = lanes[index].GetComponentsInChildren<BoxCollider>().First(collider => collider.name == "Lane");
            lane.LaunchPosition = new Vector3(bed.bounds.center.x, original.transform.position.y, original.transform.position.z);
            lane.Rack = rackModels[index].gameObject.AddComponent<BowlingBallRack>();
            lane.Rack.Configure(lane, ballsByRack[index], manager, score, original, kinectBridge);
            float ground = lanes[index].Find("Approach").GetComponent<BoxCollider>().bounds.max.y;
            var zoneObject = new GameObject($"Lane {lane.Number} Start Circle");
            zoneObject.transform.SetParent(lane.transform);
            zoneObject.transform.position = new Vector3(bed.bounds.center.x, ground + .012f, -.9f);
            zoneObject.AddComponent<BowlingLaneZone>().Configure(lane, ui);
        }

        original.gameObject.SetActive(false);
    }
}

