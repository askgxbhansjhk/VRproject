"""把 compare() 的结果渲染成好读的中文文本，供命令行/日志/演示使用。"""

from compare.joints import UTD_JOINTS

JOINT_CN = {
    "head": "头",
    "shoulder_center": "肩中心",
    "spine": "脊柱",
    "hip_center": "髋中心",
    "left_shoulder": "左肩",
    "left_elbow": "左肘",
    "left_wrist": "左腕",
    "left_hand": "左手",
    "right_shoulder": "右肩",
    "right_elbow": "右肘",
    "right_wrist": "右腕",
    "right_hand": "右手",
    "left_hip": "左髋",
    "left_knee": "左膝",
    "left_ankle": "左踝",
    "left_foot": "左脚",
    "right_hip": "右髋",
    "right_knee": "右膝",
    "right_ankle": "右踝",
    "right_foot": "右脚",
}

ANGLE_CN = {
    "left_elbow": "左肘",
    "right_elbow": "右肘",
    "left_shoulder_elevation": "左肩抬升",
    "right_shoulder_elevation": "右肩抬升",
    "left_shoulder_abduction": "左肩外展",
    "right_shoulder_abduction": "右肩外展",
    "left_knee": "左膝",
    "right_knee": "右膝",
    "trunk_lean": "躯干前倾",
    "trunk_rotation": "躯干转体",
    "wrist_above_hip": "右腕相对髋高",
}

KEY_ANGLE_ORDER = ["right_elbow", "right_shoulder_elevation", "right_shoulder_abduction",
                   "trunk_lean", "trunk_rotation", "right_knee"]


def _bar(score: float, width: int = 24) -> str:
    filled = int(round(score / 100 * width))
    return "█" * filled + "░" * (width - filled)


def _line(char: str = "─", width: int = 66) -> str:
    return char * width


def format_report(result: dict, title: str = "保龄球动作比对") -> str:
    rmse = result["rmse"]
    match = result.get("match", {})
    tempo = result.get("tempo", {})
    rel = result.get("reliability", {})
    angles = result.get("angles", {}).get("mae_deg", {})

    out = [
        _line("═"),
        f" {title}",
        _line("═"),
        f" 相似度    {result['similarity']:5.1f} / 100  {_bar(result['similarity'])}  {result['verdict']}",
        f" 最近示范  {match.get('reference', '-')}  (DTW 距离 {match.get('dtw_distance', 0):.3f})",
        f" 整体偏差  {rmse['overall_cm']:.1f} cm   落在参考正常范围 {result['inside_template_band'] * 100:.0f}%",
        f" 节奏      {tempo.get('live_seconds')} s vs 标准 {tempo.get('reference_seconds')} s"
        f"（{tempo.get('speed_ratio')}×）",
        f" 可疑帧    {rel.get('suspicious_frame_ratio', 0) * 100:.0f}%  "
        f"（遮挡/丢帧越多，分数越不可信）",
        _line(),
        " 偏差最大的关节：",
    ]
    for i, item in enumerate(rmse["worst_joints"], 1):
        cn = JOINT_CN.get(item["joint"], item["joint"])
        out.append(f"   {i}. {cn:<6s} {item['error_cm']:5.1f} cm")

    out.append(_line())
    out.append(" 关键角度平均差：")
    parts = []
    for name in KEY_ANGLE_ORDER:
        if name in angles:
            parts.append(f"{ANGLE_CN.get(name, name)} {angles[name]:.1f}°")
    for k in range(0, len(parts), 3):
        out.append("   " + "   ".join(parts[k:k + 3]))

    phase = result.get("phases", {}).get("right_wrist", {})
    if phase:
        live, ref = phase["live"], phase["reference"]
        out.append(_line())
        out.append(" 持球手轨迹（相对髋部高度，1.0 = 一个躯干长）：")
        out.append(f"   引臂最低 {live['min']:+.2f} @ {live['min_at'] * 100:.0f}%   "
                   f"随挥最高 {live['max']:+.2f} @ {live['max_at'] * 100:.0f}%")
        out.append(f"   标准参考 最低 {ref['min']:+.2f} @ {ref['min_at'] * 100:.0f}%   "
                   f"最高 {ref['max']:+.2f} @ {ref['max_at'] * 100:.0f}%")

    out.append(_line("═"))
    return "\n".join(out)


def print_report(result: dict, title: str = "保龄球动作比对") -> None:
    print(format_report(result, title))
