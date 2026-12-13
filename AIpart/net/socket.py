import logging
import socket
import threading
import json
import time
import traceback

from util.dispatcher import Dispatcher
from util.module.kinect_data_parser import Kinect


class Socket:
    def __init__(self, host, port, mode='server'):
        self.host = host
        self.port = port
        self.socket = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
        if mode == 'server':
            self.socket.bind((host, port))
        self.socket.listen(5)
        self.socket.settimeout(1)

    def accept(self):
        try:
            conn, addr = self.socket.accept()
            return conn, addr
        except socket.timeout:
            return None, None

    def sendData(self, _class, _data):
        conn, addr = self.socket.accept()
        conn.sendall(json.dumps({'Class': _class, 'Data': _data}).encode('utf-8'))
        # self.socket.connect((self.host, self.port))
        # self.socket.sendall(json.dumps({'class': _class, 'data': _data}).encode('utf-8'))

    def close(self):
        self.socket.close()

    def __del__(self):
        self.close()


class SocketManager:
    def __init__(self):
        super().__init__()
        self.socket_client = Socket('127.0.0.1', 14849)
        self.socket_server = Socket('127.0.0.1', 14850)
        self.kinect = Kinect()
        self.dispatcher = Dispatcher(self.socket_server, self.socket_client, kinect=self.kinect)

    def listen(self):
        def worker():
            while True:
                conn, addr = self.socket_server.accept()
                if conn is not None:
                    logging.info('Successful connection Found! Connected by', addr)
                    break
            has_data = True
            record_time = time.time()
            try:
                while True:
                    data = conn.recv(1024)
                    # 如果还有数据，继续接收
                    if data and data != '':
                        parsed = json.loads(data)
                        self.dispatcher.dispatch(parsed['Class'], parsed['Data'])
                        # Send back when use ApiFox
                        # conn.sendall(json.dumps({'Class': 'RULA', 'Data': self.kinect.rula_score}).encode('utf-8'))
                        # conn.sendall(
                        #     json.dumps({'Class': 'Angle', 'Data': self.kinect.latest_joint_angle}).encode('utf-8'))
                        conn.close()
                        break
                    if not has_data and time.time() - record_time > 60:
                        logging.info('No data received for 60 seconds, retry connection...')
                        break
                    else:
                        has_data = True
                        record_time = time.time()
                self.listen()
            except:
                traceback.print_exc()
                conn.close()
                self.listen()

        threading.Thread(target=worker, daemon=True).start()
