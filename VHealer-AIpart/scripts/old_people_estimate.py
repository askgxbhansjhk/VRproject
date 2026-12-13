import numpy as np
import time


class Chair_stand_test:
    def __init__(self, pose):
        self.pose = pose
        self.Start = 'Yes'
        self.counts = 0
        self.start_time = None
        self.end_time = None
        self.threshold = 5  # 达到位置的阈值次数
        self.target_position = 0.05  # 目标位置

    def start_timer(self):
        self.start_time = time.time()

    def stop_timer(self):
        self.end_time = time.time()

    def update_position(self, new_pose):
        # 判断是否站起
        if new_pose >= self.target_position:
            self.counts += 1

        # 判断是否站起5次
        if self.counts >= self.threshold:
            self.stop_timer()

    def elapsed_time(self):
        if self.stop_timer and self.end_time:
            return self.end_time - self.start_time
        else:
            return None

    def get_cost_time(self):
        if self.Start == 'Yes':
            self.start_timer()
            for i in range(1800):
                self.update_position(self.pose[2, 20])

                if self.elapsed_time() is not None:
                    cost_time = self.elapsed_time()
                    return cost_time
        else:
            print('Test Not Begin')


class Balance_tests:
    def __init__(self, pose):
        self.pose = pose
        self.Feet_Together = 'No'
        self.Semi_Tandem = 'No'
        self.Full_Tandem = 'No'

    def start_timer(self):
        self.start_time = time.time()

    def stop_timer(self):
        self.end_time = time.time()

    def cal_center_point(self, a, b, c, d):
        return ((a - b) / 2) + b, ((c - d) / 2) + d

    def get_time(self, time):
        center_1, center_2 = self.cal_center_point(self.pose[0, 19], self.pose[0, 18], self.pose[0, 15],
                                                   self.pose[0, 14])
        distance_with_center = center_1 - center_2
        if distance_with_center < 0.005:
            self.Feet_Together = 'Yes'
            self.start_timer()
            if distance_with_center > 0.005:
                self.stop_timer()
                self.Feet_Together = 'No'
                time['Feet_together'] = self.end_time - self.start_time
        elif center_2 - self.pose[0, 14] - 0.001 <= distance_with_center <= center_2 - self.pose[0, 14] + 0.001:
            self.Semi_Tandem = 'Yes'
            self.start_timer()
            if (distance_with_center >= center_2 - self.pose[0, 14] + 0.001 or
                    distance_with_center <= center_2 - self.pose[0, 14] - 0.001):
                self.stop_timer()
                self.Semi_Tandem = 'No'
                time['Semi_Tandem'] = self.end_time - self.start_time
        elif center_2 - self.pose[0, 14] + self.pose[0, 19] - center_1 - 0.001 <= distance_with_center <= center_2 - \
                self.pose[0, 14] + self.pose[0, 19] - center_1 - 0.001:
            self.Full_Tandem = 'Yes'
            self.start_timer()
            if (distance_with_center >= center_2 - self.pose[0, 14] + self.pose[0, 19] - center_1 - 0.001 or
                    distance_with_center <= center_2 - self.pose[0, 14] + self.pose[0, 19] - center_1 - 0.001):
                self.stop_timer()
                self.Full_Tandem = 'No'
                time['Full_Tandem'] = self.end_time - self.start_time
        else:
            print('Foot Not belong any test type')

        if time['Feet_together'] < 10:
            print('Balance Test is End')
        elif time['Semi_Tandem'] < 10:
            print('Balance Test is End')
            return time
        else:
            return time


class Gait_speed_test:
    def __init__(self, pose):
        self.pose = pose
        self.start_for_4_Meter = 'Yes'
        self.start_for_3_Meter = 'Yes'
        self.stop_for_4_Meter = 'Yes'
        self.stop_for_3_Meter = 'Yes'

    def start_timer(self):
        self.start_time = time.time()

    def stop_timer(self):
        self.end_time = time.time()

    def get_time(self, time):
        if self.start_for_4_Meter == 'Yes':
            self.start_timer()
            if self.stop_for_4_Meter == 'Yes':
                self.stop_timer()
                time['for_4_Meter'] = self.end_time - self.start_time
                return time
        elif self.start_for_3_Meter == 'Yes':
            self.start_timer()
            if self.stop_for_3_Meter == 'Yes':
                self.stop_timer()
                time['for_3_Meter'] = self.end_time - self.start_time
                return time
        else:
            print('Test Not Begin')


class Estimate_score:
    def __init__(self, path):
        self.original_pose = self.read_skeleton(path)
        self.pose = self.original_pose[:, 0, :]
        self.score = {}
        self.time = {}

    def read_skeleton(self, path):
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

    def estimate_score(self):
        self.time['Chair_stand_test'] = Chair_stand_test(self.pose).get_cost_time()

        # Chair Stand Test
        if self.time['Chair_stand_test'] <= 11.19:
            self.score['Chair_stand_Score'] = 4
        elif 11.19 < self.time['Chair_stand_test'] <= 13.69:
            self.score['Chair_stand_Score'] = 3
        elif 13.69 < self.time['Chair_stand_test'] <= 16.69:
            self.score['Chair_stand_Score'] = 2
        elif 16.60 < self.time['Chair_stand_test'] <= 60:
            self.score['Chair_stand_Score'] = 1
        else:
            self.score['Chair_stand_Score'] = 0

        # Balance Test
        self.time = Balance_tests(self.pose).get_time(self.time)
        if self.time['Feet_together'] >= 10:
            self.score['Balance_test'] = 1
        elif self.time['Semi_Tandem'] >= 10:
            self.score['Balance_test'] += 1
        elif self.time['Full_Tandem'] >= 10:
            self.score['Balance_test'] += 2
        elif 3 <= self.time['Full_Tandem'] <= 9.99:
            self.score['Balance_test'] += 1
        else:
            self.score['Balance_test'] += 0

        # Gait speed test
        self.time = Gait_speed_test(self.pose).get_time(self.time)
        if self.time['for_4_Meter'] < 4.82:
            self.score['Gait_speed_test_4'] = 4
        elif 4.82 <= self.time['for_4_Meter'] <= 6.2:
            self.score['Gait_speed_test_4'] = 3
        elif 6.21 <= self.time['for_4_Meter'] <= 8.70:
            self.score['Gait_speed_test_4'] = 2
        elif 8.7 < self.time['for_4_Meter']:
            self.score['Gait_speed_test_4'] = 1

        if self.time['for_4_Meter'] < 3.62:
            self.score['Gait_speed_test_3'] = 4
        elif 3.62 <= self.time['for_4_Meter'] <= 4.65:
            self.score['Gait_speed_test_3'] = 3
        elif 4.66 <= self.time['for_4_Meter'] <= 6.52:
            self.score['Gait_speed_test_3'] = 2
        elif 6.52 < self.time['for_4_Meter']:
            self.score['Gait_speed_test_3'] = 1

        self.score['Gait_speed_test'] = self.score['Gait_speed_test_3'] + self.score['Gait_speed_test_4']
        return self.score


if __name__ == '__main__':
    path = 'C:/Users/qc228/Desktop/1.txt'
    # 计算角度并评估得到分数
    Estimate_score = Estimate_score(path)
    score = Estimate_score.estimate_score()
    print(score)
    # # 设置 'utf-8' 编码,保存分数为json文件
    # with open("score.json", "w", encoding='utf-8') as f:
    #     f.write(json.dumps(score, ensure_ascii=False, indent=4))
