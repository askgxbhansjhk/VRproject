import base64
import struct

import numpy as np

from core.scorer import Get_RULA_score


def process_received_data(data):
    # 濡傛灉鏁版嵁鏄瓧绗︿覆锛岃浆鎹㈡垚byte鏁扮粍
    data = bytearray(base64.b64decode(data))
    # 瑙ｆ瀽鏁版嵁
    coordinates, orientation = [], []
    for i in range(25):
        x, y, z = struct.unpack('fff', data[i * 12:(i + 1) * 12])
        coordinates.append((x, y, z))
    for i in range(25):
        head = 12 * 25
        x, y, z, w = struct.unpack('ffff', data[head + i * 16:head + (i + 1) * 16])
        orientation.append((x, y, z, w))

    # print(orientation)
    return coordinates, orientation


class Kinect:
    def __init__(self):
        self.record_flag = False
        self.latest_joint_frame = None
        self.latest_joint_angle = None
        self.latest_orientation_frame = None
        self.rula_score = None
        self.frames_record = []
        self.get_RULA_score = Get_RULA_score()

    def update(self, src):
        self.latest_joint_frame, self.latest_orientation_frame = process_received_data(src)
        _last_joint_frame = np.array(self.latest_joint_frame).T
        # with open('data.txt', 'a') as f:
        #     data = _last_joint_frame.flatten().tolist()
        #     f.write(str(data)[1:-1] + '\n')
        _last_orientation_frame = np.array(self.latest_orientation_frame).T

        angle = self.get_RULA_score.update_angle(pose=_last_joint_frame)
        self.latest_joint_angle = angle
        score = self.get_RULA_score.cal_score(angle)
        RULA_score = self.get_RULA_score.get_score(score)
        self.rula_score = {**score, "RULA_Score": RULA_score}

        # self.rula_score = scorer.Get_RULA_score().cal_score(_last_joint_frame)
        if self.record_flag:
            self.frames_record.append(self.latest_joint_frame)

    def startRecord(self):
        self.record_flag = True

    def endRecord(self):
        output = self.frames_record
        self.frames_record = []
        self.record_flag = False
        return output

