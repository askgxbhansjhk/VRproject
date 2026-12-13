import logging
import socket
import threading
import json
import time
import traceback

from util.dispatcher import Dispatcher
from core.kinect_data_parser import Kinect


class Socket:
    def __init__(self, host, port, mode='server'):
        self.host = host
        self.port = port
        self.mode = mode
        self.socket = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
        self.socket.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)

        # 【核心修改】：用来保存已经连接的客户端
        self.active_client_conn = None

        if mode == 'server':
            self.socket.bind((host, port))
            self.socket.listen(5)
            self.socket.settimeout(1)
        else:
            self.socket.settimeout(3)

    def accept(self):
        try:
            conn, addr = self.socket.accept()
            self.active_client_conn = conn  # 保存连接
            return conn, addr
        except socket.timeout:
            return None, None
        except Exception as e:
            return None, None

    def sendData(self, _class, _data):
        if self.active_client_conn is not None:
            try:
                msg = json.dumps({'Class': _class, 'Data': _data}).encode('utf-8') + b'\n'
                self.active_client_conn.sendall(msg)
                # 发完立刻关闭连接，因为 Unity 端收完也会关闭重连
                self.active_client_conn.close()
                self.active_client_conn = None
            except Exception as e:
                print(f"发送数据失败，可能客户端已断开: {e}")
                self.active_client_conn = None

    def close(self):
        if self.socket:
            self.socket.close()

    def __del__(self):
        self.close()


class SocketManager:
    def __init__(self):
        super().__init__()
        self.socket_server = Socket('127.0.0.1', 14850, mode='server')
        self.socket_client = Socket('127.0.0.1', 14849, mode='server')

        self.kinect = Kinect()
        self.dispatcher = Dispatcher(self.socket_server, self.socket_client, kinect=self.kinect)

    def listen(self):
        def worker():
            print("Socket Server 正在监听 14850 端口...")
            while True:
                conn, addr = self.socket_server.accept()
                if conn is not None:
                    print(f'Successful connection Found! Connected by {addr}')
                    try:
                        buffer = b""
                        while True:
                            data = conn.recv(4096)
                            if not data:
                                break

                            buffer += data
                            while b'\n' in buffer:
                                line, buffer = buffer.split(b'\n', 1)
                                if line.strip():
                                    try:
                                        parsed = json.loads(line.decode('utf-8'))
                                        self.dispatcher.dispatch(parsed['Class'], parsed['Data'])
                                    except json.JSONDecodeError:
                                        pass
                                    except Exception as e:
                                        print(f"分发数据时出错: {e}")
                    except Exception as e:
                        print(f"连接处理异常: {e}")
                    finally:
                        conn.close()
                        print(f"连接 {addr} 已断开")

        threading.Thread(target=worker, daemon=True).start()