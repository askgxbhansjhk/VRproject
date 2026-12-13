import base64
import json
import traceback

from compare.bridge import BRIDGE
from core.config import Config
from core.kinect_data_parser import Kinect


# noinspection PyTypeChecker
class Dispatcher:
    def __init__(self, server_socket, client_socket, kinect: Kinect) -> None:
        self.kinect = kinect
        self.server_socket = server_socket
        self.client_socket = client_socket
        self.config_manager = Config(context=kinect.get_RULA_score)

        # 实时骨架是连续送入的，比对需要一次完整动作：用会话开关切出这一段。
        # 会话放在进程级单例里，socket 和 HTTP(VR) 两条通道共用同一份状态。
        self.session = BRIDGE.session
        BRIDGE.add_listener(self._on_compare_result)

    def dispatch(self, _class: str, _data: object) -> None:
        print(f'>>> dispatch 被调用: Class={_class}')
        if _class == 'kinect':
            # print('RULA:', _data)
            self.kinect.update(src=_data)
            try:
                self.session.on_frame(self.kinect.latest_joint_frame)
            except Exception:
                traceback.print_exc()
            # Send back when not use ApiFox
            self.client_socket.sendData('RULA', self.kinect.rula_score)
            self.client_socket.sendData('Angle', self.kinect.latest_joint_angle)
            # print('Angle:', self.kinect.latest_joint_angle)

        elif _class == 'CompareStart':
            # 客户端/界面点“开始”：从下一帧起录入一次动作
            status = self.session.start()
            self.client_socket.sendData('CompareStatus', status)

        elif _class == 'CompareStop':
            # “结束”：立即结束录入并异步比对
            status = self.session.stop()
            self.client_socket.sendData('CompareStatus', status)

        elif _class == 'CompareStatus':
            self.client_socket.sendData('CompareStatus', self.session.status())

        elif _class == 'SettingChange':
            _data = base64.b64decode(_data).decode('utf-8')
            setting = json.loads(_data)  # type:dict
            self.config_manager.set(list(setting.keys())[0], list(setting.values())[0])
            print('SettingChange:', setting)

        elif _class == 'InitSetting':
            config = self.config_manager.config
            self.client_socket.sendData('InitSetting', config)
            print('InitSetting:', config)

    def _on_compare_result(self, result: dict) -> None:
        """比对完成后回传客户端；回传失败也不影响报告落盘。"""
        try:
            self.client_socket.sendData('CompareResult', result)
        except Exception:
            traceback.print_exc()
        print(f"[Compare] 完成：相似度 {result['similarity']}（{result['verdict']}）")
