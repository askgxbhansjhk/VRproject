using UnityEngine;
using Valve.VR.InteractionSystem;

public sealed class BowlingLaneZone : MonoBehaviour
{
    private const float Radius = .8f;
    private BowlingLane lane;
    private BowlingUIState ui;
    private Material circleMaterial;

    public void Configure(BowlingLane owner, BowlingUIState menu)
    {
        lane = owner;
        ui = menu;
        var shader = Shader.Find("Sprites/Default");
        if (!shader) return;
        circleMaterial = new Material(shader);
        var ring = gameObject.AddComponent<LineRenderer>();
        ring.sharedMaterial = circleMaterial;
        ring.useWorldSpace = false;
        ring.loop = true;
        ring.positionCount = 48;
        ring.widthMultiplier = .035f;
        ring.startColor = ring.endColor = new Color(.2f, .9f, 1f);
        for (int index = 0; index < ring.positionCount; index++)
        {
            float angle = index * 2f * Mathf.PI / ring.positionCount;
            ring.SetPosition(index, new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * Radius);
        }
    }

    private void Update()
    {
        var player = Player.instance;
        if (!player || !player.hmdTransform || !ui) return;
        Vector3 offset = player.hmdTransform.position - transform.position;
        bool inside = new Vector2(offset.x, offset.z).sqrMagnitude <= Radius * Radius && Mathf.Abs(offset.y) <= 3f;
        ui.SetLanePresence(lane, inside);
    }

    private void OnDisable()
    {
        if (ui && lane) ui.SetLanePresence(lane, false);
    }

    private void OnDestroy()
    {
        if (circleMaterial) Destroy(circleMaterial);
    }
}
