import numpy as np
from matplotlib import pyplot as plt


def cal_score(angle):
    _score = {}

    # 上臂得分
    if -20 <= angle['Upper_Arm_right_angle'] <= 20:
        _score['Upper_Arm_right_Score'] = 1
    elif 20 < angle['Upper_Arm_right_angle'] <= 45 or -20 > angle['Upper_Arm_right_angle']:
        _score['Upper_Arm_right_Score'] = 2
    elif 45 < angle['Upper_Arm_right_angle'] <= 90:
        _score['Upper_Arm_right_Score'] = 3
    else:
        _score['Upper_Arm_right_Score'] = 4

    _score['Upper_Arm_Score'] = _score['Upper_Arm_right_Score']

    # 下臂得分
    if 70 <= angle['Lower_Arm_right_angle'] <= 120:
        _score['Lower_Arm_right_Score'] = 1
    else:
        _score['Lower_Arm_right_Score'] = 2

    _score['Lower_Arm_Score'] = _score['Lower_Arm_right_Score']

    # 手腕得分
    if angle['Wrist_angle'] == 180:
        _score['Wrist_Score'] = 1
    elif 165 <= angle['Wrist_angle'] <= 180:
        _score['Wrist_Score'] = 2
    else:
        _score['Wrist_Score'] = 3

    # 脖子得分
    if 80 <= angle['Neck_angle'] <= 90:
        _score['Neck_Score'] = 1
    elif 70 <= angle['Neck_angle'] < 90:
        _score['Neck_Score'] = 2
    elif angle['Neck_angle'] < 70:
        _score['Neck_Score'] = 3
    else:
        _score['Neck_Score'] = 4

    # 躯干得分
    if angle['Trunk_angle'] == 0:
        _score['Trunk_Score'] = 1
    elif 0 < angle['Trunk_angle'] <= 20:
        _score['Trunk_Score'] = 2
    elif 20 < angle['Trunk_angle'] <= 60:
        _score['Trunk_Score'] = 3
    else:
        _score['Trunk_Score'] = 4

    # 腿部得分
    if angle['Leg_right_angle'] == angle['Leg_left_angle'] == 180:
        _score['Leg_Score'] = 1
    elif angle['Leg_right_angle'] == 180 and angle['Leg_left_angle'] <= 180:
        _score['Leg_Score'] = 2
    elif 120 <= angle['Leg_right_angle'] <= 150:
        _score['Leg_Score'] = 3
    else:
        _score['Leg_Score'] = 3

    # print("Upper_Arm_Score =", _score['Upper_Arm_Score'])  # 上臂最终得分
    # print("Lower_Arm_Score =", _score['Lower_Arm_Score'])  # 下臂最终得分
    # print("Wrist_Score =", _score['Wrist_Score'])  # 手腕最终得分
    # print("Neck_Score = ", _score['Neck_Score'])  # 脖子最终得分
    # print("Trunk_Score = ", _score['Trunk_Score'])  # 躯干最终得分
    # print("Leg_Score = ", _score['Leg_Score'])  # 腿部最终得分

    _score.pop('Upper_Arm_right_Score')
    _score.pop('Lower_Arm_right_Score')

    return _score


def cal_angle(x, y):
    # 计算长度
    length_x = np.linalg.norm(x)
    length_y = np.linalg.norm(y)
    # 点积
    dot_product = np.dot(x, y)
    # 计算余弦值
    cosine_angle = dot_product / (length_x * length_y)
    # 计算角度（以弧度为单位）
    angle = np.arccos(cosine_angle)
    # 将弧度转换为度
    angle_degrees = np.degrees(angle)

    return angle_degrees


def cal_rula_score(pose, orientation):
    angle = {
        'Upper_Arm_right_angle': cal_angle(pose[:, 6] - pose[:, 4], pose[:, 1] - pose[:, 20]),
        'Lower_Arm_right_angle': cal_angle(pose[:, 6] - pose[:, 5], pose[:, 4] - pose[:, 5]),
        'Upper_Arm_left_angle': cal_angle(pose[:, 10] - pose[:, 8], pose[:, 1] - pose[:, 20]),
        'Lower_Arm_left_angle': cal_angle(pose[:, 10] - pose[:, 9], pose[:, 8] - pose[:, 9]),
        'Wrist_angle': cal_angle(pose[:, 10] - pose[:, 11], pose[:, 23] - pose[:, 11]),
        'Neck_angle': cal_angle(pose[:, 3] - pose[:, 2], [0.00, 0.01, 0.00]),
        'Trunk_angle': cal_angle(pose[:, 20] - pose[:, 0], [0.00, 0.00, 0.01]),
        'Leg_right_angle': cal_angle(pose[:, 16] - pose[:, 17], pose[:, 18] - pose[:, 17]),
        'Leg_left_angle': cal_angle(pose[:, 12] - pose[:, 13], pose[:, 14] - pose[:, 13])
    }

    return cal_score(angle)


def visual_skeleton(point):
    num_frame = point.shape[1]  # 帧数
    print(point.shape)  # 坐标数(3) × 帧数 × 关节数(25) × max_body(2)
    # 相邻关节标号
    arms = [23, 11, 10, 9, 8, 20, 4, 5, 6, 7, 21]  # 23 <-> 11 <-> 10 ...
    rightHand = [11, 24]  # 11 <-> 24
    leftHand = [7, 22]  # 7 <-> 22
    legs = [19, 18, 17, 16, 0, 12, 13, 14, 15]  # 19 <-> 18 <-> 17 ...
    body = [3, 2, 20, 1, 0]  # 3 <-> 2 <-> 20 ...

    # 求坐标最大值
    xmax = np.max(point[0, :, :])
    xmin = np.min(point[0, :, :])
    ymax = np.max(point[1, :, :])
    ymin = np.min(point[1, :, :])
    zmax = np.max(point[2, :, :])
    zmin = np.min(point[2, :, :])

    n = 0  # 从第n帧开始展示
    m = num_frame  # 到第m帧结束，n<m<row
    plt.figure()
    plt.ion()
    plot3D = plt.subplot(projection='3d')
    plot3D.view_init(120, -90)  # 改变视角
    Expan_Multiple = 1.4  # 坐标扩大倍数，绘图较美观
    for i in range(n, m, 2):
        plt.cla()  # Clear axis, 即清除当前图形中的当前活动轴, 其他轴不受影响
        # 画出两个body所有关节
        plot3D.scatter(point[0, :] * Expan_Multiple, point[1, :] * Expan_Multiple, point[2, :],
                       c='red', s=40.0)  # c: 颜色;  s: 大小

        # 连接第一个body的关节，形成骨骼
        plot3D.plot(point[0, arms] * Expan_Multiple, point[1, arms] * Expan_Multiple, point[2, arms],
                    c='green', lw=2.0)
        plot3D.plot(point[0, rightHand] * Expan_Multiple, point[1, rightHand] * Expan_Multiple,
                    point[2, rightHand], c='green', lw=2.0)  # c: 颜色;  lw: 线条宽度
        plot3D.plot(point[0, leftHand] * Expan_Multiple, point[1, leftHand] * Expan_Multiple,
                    point[2, leftHand], c='green', lw=2.0)
        plot3D.plot(point[0, legs] * Expan_Multiple, point[1, legs] * Expan_Multiple, point[2, legs],
                    c='green', lw=2.0)
        plot3D.plot(point[0, body] * Expan_Multiple, point[1, body] * Expan_Multiple, point[2, body],
                    c='green', lw=2.0)

        plot3D.text(xmax - 0.3, ymax + 1.1, zmax + 0.3, 'frame: {}/{}'.format(i, num_frame - 1))  # 文字说明
        plot3D.set_xlim3d(xmin - 0.5, xmax + 0.5)  # x坐标范围
        plot3D.set_ylim3d(ymin - 0.3, ymax + 0.3)  # y坐标范围
        plot3D.set_zlim3d(zmin - 0.3, zmax + 0.3)  # z坐标范围
        plt.pause(0.05)  # 停顿延时

    plt.ioff()
    plt.show()
