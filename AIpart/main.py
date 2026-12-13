import traceback

from matplotlib import pyplot as plt
import pika
import struct
from net.socket import SocketManager

frames = []


def process_received_data(data):
    # 解析数据
    num_elements = len(data) // 12
    coordinates = []
    for i in range(num_elements):
        x, y, z = struct.unpack('fff', data[i * 12:(i + 1) * 12])
        coordinates.append((x, y, z))
    return coordinates


def update_frame(data):
    processed = process_received_data(data)
    x = [coord[0] for coord in processed]
    y = [coord[1] for coord in processed]
    z = [coord[2] for coord in processed]
    return x, y, z
    scatter._offsets3d = (x, y, z)


def init():
    scatter._offsets3d = ([], [], [])
    return scatter,


def animate(frame):
    data = conn.recv(1024)
    update_frame(data)
    return scatter,


import threading
import time

if __name__ == '__main__':
    fig = plt.figure()
    ax = fig.add_subplot(111, projection='3d')
    scatter = ax.scatter([], [], [], c='red', marker='o')

    print('Socket Server Running...')
    server = SocketManager()
    server.listen()

    import http
    import http.client
    import json
    while True:
        try:
            conn = http.client.HTTPConnection("192.168.31.127", 14851)
            conn.request("GET", "/data")
            res = conn.getresponse()
            print(res.status, res.reason)
            data = res.read()
            print(data)
            # p = json.loads(data.decode('utf-8'))
            # print(p)
            conn.close()
        except:
            traceback.print_exc()
            pass
        time.sleep(1.28)

    import flask
    import json

    app = flask.Flask(__name__)


    data = None

    @app.route('/', methods=['POST'])
    def get_data():
        global data
        data = flask.request.get_json()
        server.socket_client.sendData('HSBC', data.get('Data'))
        print(data)
        plt.plot(data.get('Data').get('ac_data'))
        plt.show()
        # 清除图像，以使得前后两幅图像不会重叠
        plt.clf()

        # Socket 向1234端口发送数据

        s = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
        s.connect(('127.0.0.1', 14849))
        conn, addr = s.accept()
        conn.sendall(json.dumps(data).encode('utf-8'))
        conn.close()

        return json.dumps({'Status': 1})


    # socket
    @app.route('/', methods=['GET'])
    def get_socket_data():
        return data or json.dumps({'Class': "NULL", "Data": None})


    app.run(host='0.0.0.0', port=14851)

    while True:
        while True:
            conn, addr = server.accept()
            if conn is not None:
                print('Connected by', addr)
                break
        has_data = False
        while True:
            data = conn.recv(1024)
            if data:
                has_data = True
                f = process_received_data(data)
                frames.append(f)
                print(f)
    
            if not data and has_data:
                break
    
        pose = np.array(frames)
        pose = pose.reshape(3, 25, -1)
        score = cal_arms_score(pose)
        max_score = max(score, key=lambda item: item['Upper_Arm_Score'] + item['Lower_Arm_Score'])
        print(max_score)
        print()

    num_frames = 100000  # 设置动画帧数
    ani = animation.FuncAnimation(fig, animate, init_func=init, frames=num_frames, blit=True, interval=10, repeat=False)
    plt.show(block=False)

    while True:
        plt.pause(0)
