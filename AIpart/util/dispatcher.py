import base64
import json

from util.module.config import Config
from util.module.kinect_data_parser import Kinect


# noinspection PyTypeChecker
class Dispatcher:
    def __init__(self, server_socket, client_socket, kinect: Kinect) -> None:
        self.kinect = kinect
        self.server_socket = server_socket
        self.client_socket = client_socket
        self.config_manager = Config(context=kinect.get_RULA_score)

    def dispatch(self, _class: str, _data: object) -> None:
        if _class == 'kinect':
            # print('RULA:', _data)
            self.kinect.update(src=_data)
            # Send back when not use ApiFox
            self.client_socket.sendData('RULA', self.kinect.rula_score)
            self.client_socket.sendData('Angle', self.kinect.latest_joint_angle)
            # print('Angle:', self.kinect.latest_joint_angle)

        elif _class == 'SettingChange':
            # 解码_data
            _data = base64.b64decode(_data).decode('utf-8')
            setting = json.loads(_data)  # type:dict
            self.config_manager.set(list(setting.keys())[0], list(setting.values())[0])
            print('SettingChange:', setting)

        elif _class == 'InitSetting':
            config = self.config_manager.config
            self.client_socket.sendData('InitSetting', config)
            print('InitSetting:', config)
