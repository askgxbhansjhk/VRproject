import json

import numpy as np


def read_skeleton(path):
    # 读取txt文件
    with open(path, 'r') as file:
        # 初始化一个空列表来存储数据
        data_list = []
        # 逐行读取文件内容
        for line in file:
            # 将字符串转换为包含数值的元组
            tuple_data = eval(line.strip())
            # 将元组添加到数据列表中
            data_list.append(tuple_data)

    # 将列表转换为numpy数组，并指定形状为3x25x658
    data = np.array(data_list).transpose(2, 0, 1)
    return data


def cal_score(angle, i):
    score = {}

    # 上臂得分
    if -20 <= angle['Upper_Arm_right_angle'] <= 20:
        score['Upper_Arm_right_Score'] = 1
    elif 20 < angle['Upper_Arm_right_angle'] <= 45 or -20 > angle['Upper_Arm_right_angle']:
        score['Upper_Arm_right_Score'] = 2
    elif 45 < angle['Upper_Arm_right_angle'] <= 90:
        score['Upper_Arm_right_Score'] = 3
    else:
        score['Upper_Arm_right_Score'] = 4

    score['Upper_Arm_Score'] = score['Upper_Arm_right_Score']

    # 下臂得分
    if 70 <= angle['Lower_Arm_right_angle'] <= 120:
        score['Lower_Arm_right_Score'] = 1
    else:
        score['Lower_Arm_right_Score'] = 2

    score['Lower_Arm_Score'] = score['Lower_Arm_right_Score']

    # 手腕得分
    if angle['Wrist_right_angle'] == 180:
        score['Wrist_right_Score'] = 1
    elif 165 <= angle['Wrist_right_angle'] <= 180:
        score['Wrist_right_Score'] = 2
    else:
        score['Wrist_right_Score'] = 3

    score['Wrist_Score'] = score['Wrist_right_Score']

    print("Upper_Arm_Score =", score['Upper_Arm_Score'])  # 上臂最终得分
    print("Lower_Arm_Score =", score['Lower_Arm_Score'])  # 下臂最终得分
    print("Wrist_Score =", score['Wrist_Score'])  # 手腕最终得分

    score.pop('Upper_Arm_right_Score')
    score.pop('Lower_Arm_right_Score')
    score.pop('Wrist_right_Score')

    return score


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


def cal_arms_score(pose):
    angle = {}
    n = 0
    m = pose.shape[1]
    score = []
    for i in range(n, m):
        # 右上臂角度
        angle['Upper_Arm_right_angle'] = cal_angle(pose[:, i, 6] - pose[:, i, 4], pose[:, i, 1] - pose[:, i, 20])
        print("frame:", i, "Upper_Arm_right_angle =", angle['Upper_Arm_right_angle'])

        # 右下臂角度
        angle['Lower_Arm_right_angle'] = cal_angle(pose[:, i, 6] - pose[:, i, 5], pose[:, i, 4] - pose[:, i, 5])
        print("frame:", i, "Lower_Arm_right_angle =", angle['Lower_Arm_right_angle'])

        # 右手碗角度
        angle['Wrist_right_angle'] = cal_angle(pose[:, i, 6] - pose[:, i, 7], pose[:, i, 21] - pose[:, i, 7])
        print("frame:", i, "Wrist_right_angle =", angle['Wrist_right_angle'])

        # 左上臂角度
        angle['Upper_Arm_left_angle'] = cal_angle(pose[:, i, 10] - pose[:, i, 8], pose[:, i, 1] - pose[:, i, 20])
        print("frame:", i, "Upper_Arm_left_angle =", angle['Upper_Arm_left_angle'])

        # 左下臂角度
        angle['Lower_Arm_left_angle'] = cal_angle(pose[:, i, 10] - pose[:, i, 9], pose[:, i, 8] - pose[:, i, 9])
        print("frame:", i, "Lower_Arm_left_angle =", angle['Lower_Arm_left_angle'])

        # 左左手碗角度
        angle['Wrist_left_angle'] = cal_angle(pose[:, i, 10] - pose[:, i, 11], pose[:, i, 23] - pose[:, i, 11])
        print("frame:", i, "Wrist_left_angle =", angle['Wrist_left_angle'])

        score.append(cal_score(angle, i))

    return score


# 比较函数，根据总分进行比较
def total_score(item):
    return item['Upper_Arm_Score'] + item['Lower_Arm_Score']


def get_score():
    path = ''
    pose = read_skeleton(path)
    print(pose.shape)
    print('Read Data Done!')  # 数据读取完毕
    # 计算关节角度, 并打分
    score = cal_arms_score(pose)
    print(score)
    # 使用max()函数找到总分最大的字典
    max_score = max(score, key=total_score)
    print(max_score)
    # 设置 'utf-8' 编码
    with open("score.json", "w", encoding='utf-8') as f:
        f.write(json.dumps(max_score, ensure_ascii=False, indent=4))


if __name__ == '__main__':
    get_score()
