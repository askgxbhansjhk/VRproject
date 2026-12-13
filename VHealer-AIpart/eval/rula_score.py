import numpy as np
from eval.rula_table import RULA_Table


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

    # 将列表转换为numpy数组，并指定形状为 ?x25x658
    data = np.array(data_list).transpose(2, 0, 1)
    return data


def cal_angle(x, y):
    # 计算长度
    length_x = np.linalg.norm(x)
    length_y = np.linalg.norm(y)
    # 点积
    dot_product = np.dot(x, y)
    # 计算余弦值
    cosine_angle = dot_product / (length_x * length_y)
    # 计算角度（以弧度为单位）
    _angle = np.arccos(cosine_angle)
    # 将弧度转换为度
    angle_degrees = np.degrees(_angle)

    return angle_degrees


def cross(x, y):
    result = np.array([0.0, 0.0, 0.0])
    result[0] = x[1] * y[2] - x[2] * y[1]
    result[1] = x[2] * y[0] - x[0] * y[2]
    result[2] = x[0] * y[1] - x[1] * y[0]
    return result


class Get_RULA_score:
    def __init__(self, _path):
        self.RULA_Table = RULA_Table()
        self.original_pose = read_skeleton(_path)
        self.Arm_Wrist_Setting, self.Neck_Trunk_Legs_Setting = {}, {}

        # 手臂和手腕初始化设置
        self.pose = self.original_pose[:, 0, :]
        # 手腕设置可选 'MidRange' 'Near_or_End_of_Range'
        self.Arm_Wrist_Setting['Left_Wrist_Twist'] = 'MidRange'
        self.Arm_Wrist_Setting['Right_Wrist_Twist'] = 'MidRange'
        # 肌肉使用可选 'Static' 'Repeat'
        self.Arm_Wrist_Setting['Left_Muscle_use'] = 'Static'
        self.Arm_Wrist_Setting['Right_Muscle_use'] = 'Static'
        # 力量/负载可选 'Less_2kg' '2kg_10kg' 'Over_10kg'
        self.Arm_Wrist_Setting['Left_Arm_Load'] = 'Less_2kg'
        self.Arm_Wrist_Setting['Right_Arm_Load'] = 'Less_2kg'

        # 脖子、躯干、腿部初始化设置
        # 腿部、脚部 支撑可选 'Yes' 'No'
        self.Neck_Trunk_Legs_Setting['Leg_Feet_Supported'] = 'Yes'
        # 肌肉使用可选 'Static' 'Repeat'
        self.Neck_Trunk_Legs_Setting['Muscle_use'] = 'Static'
        # 力量 / 负载可选 'Less_2kg' '2kg_10kg' 'Over_10kg'
        self.Neck_Trunk_Legs_Setting['Leg_Load'] = 'Less_2kg'

    # 传入关节角度计算 RULA 得分
    def cal_score(self, _angle):
        _score = {}
        Upper_Arm = {}

        # Step1
        # 上臂得分
        if -20 <= _angle['Upper_Arm_right_angle'] <= 20:
            _score['Upper_Arm_right_Score'] = 1
        elif 20 < _angle['Upper_Arm_right_angle'] <= 45 or -20 > _angle['Upper_Arm_right_angle']:
            _score['Upper_Arm_right_Score'] = 2
        elif 45 < _angle['Upper_Arm_right_angle'] <= 90:
            _score['Upper_Arm_right_Score'] = 3
        else:
            _score['Upper_Arm_right_Score'] = 4
        _score['Upper_Arm_Score'] = _score['Upper_Arm_right_Score']
        # 肩膀是否抬起
        if _angle['Shoulder_Raised'] < 90:
            Upper_Arm['Shoulder_raised'] = 'Yes'
            _score['Upper_Arm_Score'] += 1
        else:
            Upper_Arm['Shoulder_raised'] = 'No'
        # 手臂是否外展
        _score['Upper_Arm_Score'] += 1

        # Step2
        # 下臂得分
        if 70 <= _angle['Lower_Arm_right_angle'] <= 120:
            _score['Lower_Arm_right_Score'] = 1
        else:
            _score['Lower_Arm_right_Score'] = 2
        _score['Lower_Arm_Score'] = _score['Lower_Arm_right_Score']
        # Across_Body
        # out_side_of_body
        _score['Lower_Arm_Score'] += 1

        _score.pop('Upper_Arm_right_Score')
        _score.pop('Lower_Arm_right_Score')

        # Step3
        # 手腕得分
        if _angle['Wrist_right_angle'] == 180:
            _score['Wrist_Score'] = 1
        elif 165 <= _angle['Wrist_right_angle'] <= 180:
            _score['Wrist_Score'] = 2
        else:
            _score['Wrist_Score'] = 3

        if _angle['Wrist_Adjustments'] < 90:
            _score['Wrist_Score'] += 1
        else:
            _score['Wrist_Score'] += 0

        # Step4
        # 手腕扭转得分
        if self.Arm_Wrist_Setting['Left_Wrist_Twist'] == self.Arm_Wrist_Setting['Right_Wrist_Twist'] == 'MidRange':
            _score['Wrist_Twist_Score'] = 1
        elif self.Arm_Wrist_Setting['Left_Wrist_Twist'] == self.Arm_Wrist_Setting[
            'Right_Wrist_Twist'] == 'Near_or_End_of_Range':
            _score['Wrist_Twist_Score'] = 2
        else:
            _score['Wrist_Twist_Score'] = 0

        # Step5
        # Look-up Posture Score in Table A

        # Step6
        # 肌肉使用得分
        if (self.Arm_Wrist_Setting['Left_Muscle_use'] == self.Arm_Wrist_Setting['Right_Muscle_use'] == 'Static'
                or self.Arm_Wrist_Setting['Left_Muscle_use'] == self.Arm_Wrist_Setting['Right_Muscle_use'] == 'Repeat'):
            _score['Muscle_Use_Score_A'] = 1
        else:
            _score['Muscle_Use_Score_A'] = 0

        # Step7
        # 力量/负载得分
        if self.Arm_Wrist_Setting['Left_Arm_Load'] == self.Arm_Wrist_Setting['Right_Arm_Load'] == 'Less_2kg':
            _score['Force/Load_Score_A'] = 0
        elif self.Arm_Wrist_Setting['Left_Arm_Load'] == self.Arm_Wrist_Setting['Right_Arm_Load'] == '2kg_10kg':
            _score['Force/Load_Score_A'] = 1
        else:
            _score['Force/Load_Score_A'] = 3

        # Step8
        # Find Row in Table C

        # Step9
        # 脖子得分
        if 80 <= _angle['Neck_angle'] <= 90:
            _score['Neck_Posture_Score'] = 1
        elif 70 <= _angle['Neck_angle'] < 90:
            _score['Neck_Posture_Score'] = 2
        elif _angle['Neck_angle'] < 70:
            _score['Neck_Posture_Score'] = 3
        else:
            _score['Neck_Posture_Score'] = 4
        # Neck_twisted
        _score['Neck_Posture_Score'] += 1
        # Neck_side_bending
        if _angle['Neck_side_bending'] < 90:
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
        _score['Trunk_Posture_Score'] += 1
        # Trunk_side_bending
        if _angle['Trunk_side_bending'] < 90:
            _score['Trunk_Posture_Score'] += 1

        # Step11
        # 腿部支撑得分
        if self.Neck_Trunk_Legs_Setting['Leg_Feet_Supported'] == 'Yes':
            _score['Legs_Score'] = 1
        else:
            _score['Legs_Score'] = 2

        # Step12
        # # Look-up Posture Score in Table B

        # Step13
        # 肌肉使用得分 B表
        if self.Neck_Trunk_Legs_Setting['Muscle_use'] == 'Static' or self.Neck_Trunk_Legs_Setting[
            'Muscle_use'] == 'Repeat':
            _score['Muscle_Use_Score_B'] = 1
        else:
            _score['Muscle_Use_Score_B'] = 0

        # Step14
        # 腿部力量/负载得分
        if self.Neck_Trunk_Legs_Setting['Leg_Load'] == 'Less_2kg':
            _score['Force/Load_Score_B'] = 0
        elif self.Neck_Trunk_Legs_Setting['Leg_Load'] == '2kg_10kg':
            _score['Force/Load_Score_B'] = 1
        else:
            _score['Force/Load_Score_B'] = 3

        # Step15
        # Find Column in Table C

        return _score

    def update_angle(self):
        # 可视化骨架数据
        # visual_skeleton(pose)
        pose = self.pose
        # print('Read Data Done!')  # 数据读取完毕
        # print(pose.shape)
        _angle = {'Upper_Arm_right_angle': cal_angle(pose[:, 6] - pose[:, 4], pose[:, 1] - pose[:, 20]),
                  'Upper_Arm_left_angle': cal_angle(pose[:, 10] - pose[:, 8], pose[:, 1] - pose[:, 20]),
                  'Shoulder_Raised': cal_angle(pose[:, 2] - pose[:, 20], pose[:, 4] - pose[:, 20])}

        # Step1
        # UpperArm: 右上臂角度
        # print("Upper_Arm_right_angle =", angle['Upper_Arm_right_angle'])
        # UpperArm: 左上臂角度
        # print("Upper_Arm_left_angle =", angle['Upper_Arm_left_angle'])
        # Shoulder_Raised
        # Arm_Abducted
        # arm_abducted: 0 20 4 5   spineBase, spineShoulder, shoulder, elbow
        ba = pose[:, 20] - pose[:, 4]
        camera_Space_Point = pose[:, 20] - pose[:, 0]
        bc = pose[:, 4] - pose[:, 5]
        camera_Space_Point2 = cross(ba, camera_Space_Point)
        ba2 = cross(camera_Space_Point2, bc)
        bc2 = cross(ba2, camera_Space_Point2)

        _angle = {**_angle, 'Arm_Abducted': cal_angle(camera_Space_Point, bc2),
                  'Lower_Arm_right_angle': cal_angle(pose[:, 6] - pose[:, 5], pose[:, 4] - pose[:, 5]),
                  'Lower_Arm_left_angle': cal_angle(pose[:, 10] - pose[:, 9], pose[:, 8] - pose[:, 9]),
                  'Wrist_right_angle': cal_angle(pose[:, 23] - pose[:, 11], [0.01, 0.00, 0.00]),
                  'Wrist_left_angle': cal_angle(pose[:, 21] - pose[:, 7], [0.01, 0.00, 0.00]),
                  'Wrist_Adjustments': cal_angle(pose[:, 23] - pose[:, 11], [0.00, 0.00, 0.01]),
                  'Neck_angle': cal_angle(pose[:, 3] - pose[:, 2], [0.01, 0.00, 0.00])
                  if (pose[:, 3] - pose[:, 2])[1] >= 0
                  else -1 * cal_angle(pose[:, 3] - pose[:, 2], [0.01, 0.00, 0.00]),
                  'Neck_side_bending': cal_angle(pose[:, 3] - pose[:, 2], [0.00, 0.00, -1.00]),
                  'Trunk_angle': cal_angle(pose[:, 20] - pose[:, 0], [0.00, 0.01, 0.00]),
                  'Trunk_side_bending': cal_angle(pose[:, 20] - pose[:, 0], [0.00, -1.0, 0.00])
                  }

        return _angle

    def get_score(self, _score):
        # A表得分
        Posture_Score_A = self.RULA_Table.RULA_A(_score)
        # 计算手腕手臂得分
        _score['Wrist/Arm_Score'] = Posture_Score_A + _score['Muscle_Use_Score_A'] + _score['Force/Load_Score_A']
        # B表得分
        Posture_Score_B = self.RULA_Table.RULA_B(_score)
        # 计算脖子、躯干、腿部得分
        _score['Neck_Trunk_Leg_Score'] = Posture_Score_B + _score['Muscle_Use_Score_B'] + _score['Force/Load_Score_B']
        # C表得分
        RULA_Score = self.RULA_Table.RULA_C(_score)

        return RULA_Score


if __name__ == '__main__':
    path = './1.txt'
    # 计算角度并评估得到分数
    Get_RULA_score = Get_RULA_score(path)
    angle = Get_RULA_score.update_angle()
    score = Get_RULA_score.cal_score(angle)
    RULA_score = Get_RULA_score.get_score(score)

    # print(angle)
    print(angle)

    # # 设置 'utf-8' 编码,保存分数为json文件
    # with open("score.json", "w", encoding='utf-8') as f:
    #     f.write(json.dumps(score, ensure_ascii=False, indent=4))