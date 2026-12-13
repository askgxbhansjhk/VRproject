import json

import numpy as np


# noinspection DuplicatedCode
class RULA_Table:
    @staticmethod
    def RULA_A(score):
        RULA_table_A = np.array([[1, 2, 2, 2, 2, 3, 3, 3],
                                 [2, 2, 2, 2, 3, 3, 3, 3],
                                 [2, 3, 3, 3, 3, 3, 4, 4],
                                 [2, 3, 3, 3, 3, 4, 4, 4],
                                 [3, 3, 3, 3, 3, 4, 4, 4],
                                 [3, 4, 4, 4, 4, 4, 5, 5],
                                 [3, 3, 4, 4, 4, 4, 5, 5],
                                 [3, 4, 4, 4, 4, 4, 5, 5],
                                 [4, 4, 4, 4, 4, 5, 5, 5],
                                 [4, 4, 4, 4, 4, 5, 5, 5], [4, 4, 4, 4, 4, 5, 5, 5],
                                 [4, 4, 4, 5, 5, 5, 6, 6],
                                 [5, 5, 5, 5, 5, 6, 6, 7],
                                 [5, 6, 6, 6, 6, 7, 7, 7],
                                 [6, 6, 6, 7, 7, 7, 7, 8],
                                 [7, 7, 7, 7, 7, 8, 8, 9],
                                 [8, 8, 8, 8, 8, 9, 9, 9],
                                 [9, 9, 9, 9, 9, 9, 9, 9]])
        RULA_table_A = RULA_table_A.reshape(6, 3, 4, 2)
        score['Table_A'] = RULA_table_A[score['Upper_Arm_Score'] - 1, score['Lower_Arm_Score'] - 1,
                                        score['Wrist_Score'] - 1, score['Wrist_Twist_Score'] - 1].__int__()
        return score['Table_A']

    @staticmethod
    def RULA_B(score):
        RULA_table_B = np.array([1, 3, 2, 3, 3, 4, 5, 5, 6, 6, 7, 7,
                                 2, 3, 2, 3, 4, 5, 5, 5, 6, 7, 7, 7,
                                 3, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 7,
                                 5, 5, 5, 6, 6, 7, 7, 7, 7, 7, 8, 8,
                                 7, 7, 7, 7, 7, 8, 8, 8, 8, 8, 8, 8,
                                 8, 8, 8, 8, 8, 8, 8, 9, 9, 9, 9, 9])
        RULA_table_B = RULA_table_B.reshape(6, 6, 2)
        score['Table_B'] = RULA_table_B[
            score['Neck_Posture_Score'] - 1, score['Trunk_Posture_Score'] - 1, score['Legs_Score'] - 1].__int__()
        return score['Table_B']

    @staticmethod
    def RULA_C(score):
        RULA_table_C = np.array([1, 2, 3, 3, 4, 5, 5,
                                 2, 2, 3, 4, 4, 5, 5,
                                 3, 3, 3, 4, 4, 5, 5,
                                 3, 3, 3, 4, 5, 6, 6,
                                 4, 4, 4, 5, 6, 7, 7,
                                 4, 4, 5, 6, 6, 7, 7,
                                 5, 5, 6, 6, 7, 7, 7,
                                 5, 5, 6, 7, 7, 7, 7])
        RULA_table_C = RULA_table_C.reshape(7, 8)
        if score['Wrist_Arm_Score'] >= 8:
            score['Wrist_Arm_Score'] = 7
        if score['Neck_Trunk_Leg_Score'] >= 7:
            score['Neck_Trunk_Leg_Score'] = 6

        return RULA_table_C[score['Wrist_Arm_Score'] - 1, score['Neck_Trunk_Leg_Score'] - 1]


def read_skeleton(_path):
    # 读取txt文件
    with open(_path, 'r') as file:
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


def cal_angle(x, y):
    # 计算长度
    length_x = np.linalg.norm(x)
    length_y = np.linalg.norm(y)
    # 【新增】：防止除以 0 导致 NaN
    if length_x == 0 or length_y == 0:
        return 0  # 如果向量长度为0，直接返回0度
    # 点积
    dot_product = np.dot(x, y)
    # 计算余弦值
    cosine_angle = dot_product / (length_x * length_y)
    # 【新增】：防止浮点数精度溢出导致 arccos 报错
    cosine_angle = np.clip(cosine_angle, -1.0, 1.0)
    # 计算角度（以弧度为单位）
    _angle = np.arccos(cosine_angle)
    # 将弧度转换为度
    angle_degrees = np.degrees(_angle)

    return int(angle_degrees)


def cross(x, y):
    result = np.array([0.0, 0.0, 0.0])
    result[0] = x[1] * y[2] - x[2] * y[1]
    result[1] = x[2] * y[0] - x[0] * y[2]
    result[2] = x[0] * y[1] - x[1] * y[0]
    return result


def get_panel(p1, p2, p3):
    a = ((p2[1] - p1[1]) * (p3[2] - p1[2]) - (p2[2] - p1[2]) * (p3[1] - p1[1]))
    b = ((p2[2] - p1[2]) * (p3[0] - p1[0]) - (p2[0] - p1[0]) * (p3[2] - p1[2]))
    c = ((p2[0] - p1[0]) * (p3[1] - p1[1]) - (p2[1] - p1[1]) * (p3[0] - p1[0]))
    d = (0 - (a * p1[0] + b * p1[1] + c * p1[2]))
    law_vector = np.array((a, b, c))
    return a, b, c, d, law_vector

def cal_obj_vector(pose, need_obj_vector):
    # 获取人体冠状面
    panel_a, panel_b, panel_c, panel_d, law_vector = get_panel(pose[:, 4], pose[:, 21], pose[:, 0])
    # 计算投影的点
    k_u = np.dot(law_vector, need_obj_vector) + panel_d
    k_d = np.sum(law_vector ** 2)
    k = -1 * k_u / k_d
    # 将投影的点带入方程
    obj_x = need_obj_vector[0] + k * law_vector[0]
    obj_y = need_obj_vector[1] + k * law_vector[1]
    obj_z = need_obj_vector[2] + k * law_vector[2]
    # 得到投影坐标
    obj_ptn = np.array([obj_x, obj_y, obj_z])
    return obj_ptn

def math_special_angle(pose, parameter):
    # Arm_Abducted
    if parameter == 'Arm_Abducted':
        elbow_left = pose[:, 5]
        obj_ptn = cal_obj_vector(pose, elbow_left)
        obj_vector = obj_ptn - pose[:, 4]
    # Trunk_angle
    elif parameter == 'Trunk_angle':
        spine_shoulder = pose[:, 20]
        obj_ptn = cal_obj_vector(pose, spine_shoulder)
        obj_vector = obj_ptn - pose[:, 0]
    else:
        pass

    return obj_vector

class Get_RULA_score:
    def __init__(self):
        self.__init_config__()
        # 手腕设置可选 'MidRange' 'Near_or_End_of_Range'
        self.Rula_Setting['Left_Wrist_Twist'] = 'MidRange'
        self.Rula_Setting['Right_Wrist_Twist'] = 'MidRange'
        # 选择 Yes or No
        self.Rula_Setting['Wrist_deviation'] = 'No'
        # 肌肉使用可选 'Static' 'Repeat'
        self.Rula_Setting['Left_Muscle_use'] = 'Static'
        self.Rula_Setting['Right_Muscle_use'] = 'Static'
        # 力量/负载可选 'Less_2kg' '2kg_10kg' 'Over_10kg'
        self.Rula_Setting['Left_Arm_Load'] = 'Less_2kg'
        self.Rula_Setting['Right_Arm_Load'] = 'Less_2kg'
        # chose intermittent or Static_or_Repeat
        self.Rula_Setting['Arm_Load_State'] = 'intermittent'

        # 脖子、躯干、腿部初始化设置
        # 腿部、脚部 支撑可选 'Yes' 'No'
        self.Rula_Setting['Leg_Feet_Supported'] = 'Yes'
        # 肌肉使用可选 'Static' 'Repeat'
        self.Rula_Setting['Muscle_use'] = 'Static'
        # 力量 / 负载可选 'Less_2kg' '2kg_10kg' 'Over_10kg'
        self.Rula_Setting['Leg_Load'] = 'Less_2kg'
        # chose intermittent or Static_or_Repeat
        self.Rula_Setting['Leg_Load_State'] = 'intermittent'

    # 传入关节角度计算 RULA 得分
    def cal_score(self, _angle):
        _score = {}
        Upper_Arm = {}

        # Step1
        # 上臂得分
        if 0 <= _angle['Upper_Arm_right_angle'] <= 20:
            _score['Upper_Arm_right_Score'] = 1
        elif 20 < _angle['Upper_Arm_right_angle'] <= 45 or -20 > _angle['Upper_Arm_right_angle']:
            _score['Upper_Arm_right_Score'] = 2
        elif 45 < _angle['Upper_Arm_right_angle'] <= 90:
            _score['Upper_Arm_right_Score'] = 3
        else:
            _score['Upper_Arm_right_Score'] = 4
        _score['Upper_Arm_Score'] = _score['Upper_Arm_right_Score']
        # 肩膀是否抬起
        if _angle['Shoulder_Raised'] < 93:
            Upper_Arm['Shoulder_raised'] = 'Yes'
            _score['Upper_Arm_Score'] += 1
        else:
            Upper_Arm['Shoulder_raised'] = 'No'
        # 手臂是否外展
        if _angle['Arm_Abducted'] > 30:
            Upper_Arm['Arm_Abducted'] = 'Yes'
            _score['Upper_Arm_Score'] += 1
        else:
            Upper_Arm['Arm_Abducted'] = 'No'

        # Step2
        # 下臂得分
        if 60 <= _angle['Lower_Arm_right_angle'] <= 100:
            _score['Lower_Arm_right_Score'] = 1
        else:
            _score['Lower_Arm_right_Score'] = 2
        _score['Lower_Arm_Score'] = _score['Lower_Arm_right_Score']

        # Across_Body
        # out_side_of_body
        if _angle['Across_midline'] == 'Yes' or _angle['Out_side_of_body'] == 'Yes':
            _score['Lower_Arm_right_Score'] += 1
        else:
            pass

        _score.pop('Upper_Arm_right_Score')
        _score.pop('Lower_Arm_right_Score')

        # Step3
        # 手腕得分
        if _angle['Wrist_right_angle'] == 0:
            _score['Wrist_Score'] = 1
        elif _angle['Wrist_right_angle'] <= 15:
            _score['Wrist_Score'] = 2
        else:
            _score['Wrist_Score'] = 3

        if self.Rula_Setting['Wrist_deviation'] == 'Yes':
            _score['Wrist_Score'] += 1
        else:
            pass

        # Step4
        # 手腕扭转得分
        if self.Rula_Setting['Left_Wrist_Twist'] == self.Rula_Setting['Right_Wrist_Twist'] == 'MidRange':
            _score['Wrist_Twist_Score'] = 1
        elif self.Rula_Setting['Left_Wrist_Twist'] == self.Rula_Setting[
            'Right_Wrist_Twist'] == 'Near_or_End_of_Range':
            _score['Wrist_Twist_Score'] = 2
        else:
            _score['Wrist_Twist_Score'] = 0

        # Step5
        # Look-up Posture Score in Table A

        # Step6
        # 肌肉使用得分
        if (self.Rula_Setting['Left_Muscle_use'] == self.Rula_Setting['Right_Muscle_use'] == 'Static'
                or self.Rula_Setting['Left_Muscle_use'] == self.Rula_Setting['Right_Muscle_use'] == 'Repeat'):
            _score['Muscle_Use_Score_A'] = 1
        else:
            _score['Muscle_Use_Score_A'] = 0

        # Step7
        # 力量/负载得分
        if self.Rula_Setting['Left_Arm_Load'] == self.Rula_Setting['Right_Arm_Load'] == 'Less_2kg':
            _score['Force_Load_Score_A'] = 0
        elif self.Rula_Setting['Left_Arm_Load'] == self.Rula_Setting['Right_Arm_Load'] == '2kg_10kg' \
                and self.Rula_Setting['Load_State'] == 'intermittent':
            _score['Force_Load_Score_A'] = 1
        elif self.Rula_Setting['Left_Arm_Load'] == self.Rula_Setting['Right_Arm_Load'] == '2kg_10kg' \
                and self.Rula_Setting['Arm_Load_State'] == 'Static_or_Repeat':
            _score['Force_Load_Score_A'] = 2
        else:
            _score['Force_Load_Score_A'] = 3

        # Step8
        # Find Row in Table C

        # Step9
        # 脖子得分
        if 0 <= _angle['Neck_angle'] <= 10:
            _score['Neck_Posture_Score'] = 1
        elif 10 <= _angle['Neck_angle'] < 20:
            _score['Neck_Posture_Score'] = 2
        elif 20 <= _angle['Neck_angle']:
            _score['Neck_Posture_Score'] = 3
        else:
            _score['Neck_Posture_Score'] = 4
            
        # Neck_twisted
        _score['Neck_Posture_Score'] += 1
        # Neck_side_bending
        if _angle['Neck_side_bending'] < 95:
            _score['Neck_Posture_Score'] += 1

        # Step10
        # 躯干得分
        if _angle['Trunk_angle'] == 0:
            _score['Trunk_Posture_Score'] = 1
        elif 0 < _angle['Trunk_angle'] <= 20:
            _score['Trunk_Posture_Score'] = 2
        elif 20 < _angle['Trunk_angle'] <= 60:
            _score['Trunk_Posture_Score'] = 3
        else:
            _score['Trunk_Posture_Score'] = 4

        # Trunk_twisted
        if _angle['Trunk_twisted'] > 10:
            _score['Trunk_Posture_Score'] += 1
        else:
            pass
        
        # Trunk_side_bending
        if _angle['Trunk_side_bending'] < 90:
            _score['Trunk_Posture_Score'] += 1

        # Step11
        # 腿部支撑得分
        if self.Rula_Setting['Leg_Feet_Supported'] == 'Yes':
            _score['Legs_Score'] = 1
        else:
            _score['Legs_Score'] = 2

        # Step12
        # # Look-up Posture Score in Table B

        # Step13
        # 肌肉使用得分 B表
        if self.Rula_Setting['Muscle_use'] == 'Static' or self.Rula_Setting[
            'Muscle_use'] == 'Repeat':
            _score['Muscle_Use_Score_B'] = 1
        else:
            _score['Muscle_Use_Score_B'] = 0

        # Step14
        # 腿部力量/负载得分
        if self.Rula_Setting['Leg_Load'] == 'Less_2kg':
            _score['Force_Load_Score_B'] = 0
        elif self.Rula_Setting['Leg_Load'] == '2kg_10kg' and self.Rula_Setting['Leg_Load_State'] == 'intermittent':
            _score['Force_Load_Score_B'] = 1
        elif self.Rula_Setting['Leg_Load'] == '2kg_10kg' and self.Rula_Setting['Leg_Load_State'] == 'Static_or_Repeat':
            _score['Force_Load_Score_B'] = 2
        else:
            _score['Force_Load_Score_B'] = 3

        # Step15
        # Find Column in Table C
        # print(_score)
        return _score

    @staticmethod
    def update_angle(pose):
        # 可视化骨架数据
        # visual_skeleton(pose)
        # print('Read Data Done!')  # 数据读取完毕
        # print(pose.shape)

        # Step1: UpperArm: 右上臂角度, 左上臂角度, Shoulder_Raised, Arm_Abducted
        _angle = {'Upper_Arm_left_angle': cal_angle(pose[:, 6] - pose[:, 4], pose[:, 1] - pose[:, 20]),
                  'Upper_Arm_right_angle': cal_angle(pose[:, 10] - pose[:, 8], pose[:, 1] - pose[:, 20]),
                  'Shoulder_Raised': cal_angle(pose[:, 2] - pose[:, 20], pose[:, 4] - pose[:, 20]),
                  'Arm_Abducted': cal_angle(math_special_angle(pose, parameter='Arm_Abducted'), pose[:, 0] - pose[:, 20])}

        _angle = {**_angle, 'Lower_Arm_left_angle': 180 - cal_angle(pose[:, 6] - pose[:, 5], pose[:, 4] - pose[:, 5]),
                  'Lower_Arm_right_angle': 180 - cal_angle(pose[:, 10] - pose[:, 9], pose[:, 8] - pose[:, 9]),
                  'Across_midline': 'Yes' if pose[2, 7] > pose[2, 20] or pose[2, 11] > pose[2, 20] else 'No',
                  'Out_side_of_body': 'Yes' if pose[2, 7] > pose[2, 4] or pose[2, 11] > pose[2, 8] else 'No',
                  'Wrist_right_angle': 180 - cal_angle(pose[:, 23] - pose[:, 11], pose[:, 10] - pose[:, 11]),
                  'Wrist_left_angle': 180 - cal_angle(pose[:, 21] - pose[:, 7], pose[:, 6] - pose[:, 7]),
                  'Neck_angle': cal_angle(pose[:, 3] - pose[:, 2], [0.00, 0.01, 0.00])
                  if (pose[:, 3] - pose[:, 2])[1] >= 0
                  else -1 * cal_angle(pose[:, 3] - pose[:, 2], [0.00, 0.01, 0.00]),
                  'Neck_side_bending': cal_angle(pose[:, 3] - pose[:, 20], pose[:, 4] - pose[:, 20]),
                  # 'Trunk_angle': cal_angle(math_special_angle(pose, parameter='Trunk_angle'), pose[:, 20] - pose[:, 0]),
                  'Trunk_angle': cal_angle(pose[:, 20] - pose[:, 0], [0.00, 0.01, 0.00]),
                  'Trunk_twisted': cal_angle([pose[0, 4] - pose[0, 8], 0.00, pose[2, 4] - pose[2, 8]],
                                             [0.0, 0.0, 0.1]),
                  'Trunk_side_bending': cal_angle(pose[:, 20] - pose[:, 0], pose[:, 12] - pose[:, 0])
                  }

        return _angle

    def get_score(self, _score):
        # A表得分
        Posture_Score_A = self.RULA_Table.RULA_A(_score).__int__()
        # 计算手腕手臂得分
        _score['Wrist_Arm_Score'] = Posture_Score_A + _score['Muscle_Use_Score_A'] + _score['Force_Load_Score_A']
        # B表得分
        Posture_Score_B = self.RULA_Table.RULA_B(_score).__int__()
        # 计算脖子、躯干、腿部得分
        _score['Neck_Trunk_Leg_Score'] = Posture_Score_B + _score['Muscle_Use_Score_B'] + _score['Force_Load_Score_B']
        # C表得分
        RULA_Score = self.RULA_Table.RULA_C(_score).__int__()

        return RULA_Score.__int__()

    def __init_config__(self):
        self.Rula_Setting, self.Rula_Setting = {}, {}
        self.RULA_Table = RULA_Table()
        with open('./config/user.json', 'r') as json_file:
            self.Rula_Setting = json.load(json_file)

    def set_config(self, key, value):
        self.Rula_Setting[key] = value
