import socket
import time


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


def main():
    print('Socket Server Running...')
    server = SocketServer('127.0.0.1', 12489)

    while True:
        print('Waiting for connection...')
        while True:
            conn, addr = server.accept()
            if conn is not None:
                print('Connected by', addr)
                break
        start_time = time.time()
        while True:
            data = conn.recv(1024)
            if data:
                print(data)
                start_time = time.time()
            if time.time() - start_time > 60:
                break


if __name__ == '__main__':
    main()
