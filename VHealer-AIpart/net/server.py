import socket
import threading
import time

import flask
import json

from compare.bridge import BRIDGE


class SocketServer:
    def __init__(self, host, port):
        self.host = host
        self.port = port
        self.socket = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
        self.socket.bind((host, port))
        self.socket.listen(5)
        self.socket.settimeout(1)

    def accept(self):
        try:
            conn, addr = self.socket.accept()
            return conn, addr
        except socket.timeout:
            return None, None

    def close(self):
        self.socket.close()

    def __del__(self):
        self.close()


class DataManager:
    def __init__(self):
        self.__data = {}

    def add_data(self, name, data):
        self.__data[name] = data

    def get_data(self, name):
        if name not in self.__data:
            return None
        return self.__data.get(name)

    def __setitem__(self, key, value):
        self.add_data(key, value)

    def __getitem__(self, item):
        return self.get_data(item)


class FlaskServer:
    def __init__(self, signal=None):
        self.app = flask.Flask(__name__)
        self.data = DataManager()
        self.signal = signal
        self.NULL = json.dumps({'Class': "NULL", "Data": None})
        self.app.add_url_rule('/', 'get_data', self.set_hssc_data, methods=['POST'])
        self.app.add_url_rule('/hssc', 'get_socket_data', self.get_hssc_data, methods=['GET'])
        self.app.add_url_rule('/openKinect', 'openKinect', self.openKinect, methods=['GET'])
        self.app.add_url_rule('/closeKinect', 'closeKinect', self.openKinect, methods=['GET'])
        self.app.add_url_rule('/message', 'message', self.get_message_data, methods=['GET'])

        # ---- 与 VR 的比对接口 ----
        self.bridge = BRIDGE
        self.app.add_url_rule('/compare/state', 'compare_state', self.compare_state, methods=['GET'])
        self.app.add_url_rule('/compare/result', 'compare_result', self.compare_result, methods=['GET'])
        self.app.add_url_rule('/compare/template', 'compare_template', self.compare_template, methods=['GET'])
        self.app.add_url_rule('/compare/start', 'compare_start', self.compare_start, methods=['POST'])
        self.app.add_url_rule('/compare/stop', 'compare_stop', self.compare_stop, methods=['POST'])

    # ---- VR 比对接口实现 ----
    def compare_state(self):
        return flask.jsonify(self.bridge.state())

    def compare_result(self):
        result = self.bridge.result()
        if result is None:
            return flask.jsonify({"status": "pending"})
        return flask.jsonify(result)

    def compare_template(self):
        return flask.jsonify(self.bridge.template_payload())

    def compare_start(self):
        return flask.jsonify(self.bridge.start())

    def compare_stop(self):
        return flask.jsonify(self.bridge.stop("vr"))

    def set_hssc_data(self):
        self.data.add_data(name='HSSC', data=flask.request.get_json())
        # print(self.data)
        return json.dumps({'Status': 1})

    def get_hssc_data(self):
        return self.data.get_data('HSSC') or self.NULL

    def get_message_data(self):
        return self.data.get_data('Message') or self.NULL

    def invoke_message(self, content: str, duration=3.0):
        def worker():
            self.data.add_data('Message', {
                'Class': 'Message',
                'Data': content
            })
            time.sleep(duration)
            self.data.add_data('Message', {
                'Class': 'Message',
                'Data': "NULL"
            })

        threading.Thread(target=worker).start()

    def openKinect(self):
        self.signal.emit('openKinect')
        return self.NULL

    def closeKinect(self):
        self.signal.emit('closeKinect')
        return self.NULL

    def listen(self):
        import threading
        threading.Thread(target=self.app.run, daemon=True, kwargs={'host': '0.0.0.0', 'port': 14851}).start()
