import socket
import json
import struct
import base64
import random


def test_full_cycle():
    # 1. 发送数据 (连 14850)
    client = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    client.connect(('127.0.0.1', 14850))

    # 造数据
    coords = []
    for i in range(25):
        coords.extend([random.uniform(0.1, 1.0), random.uniform(0.1, 1.0), random.uniform(1.0, 3.0)])
    orientations = [0.0, 0.0, 0.0, 1.0] * 25
    byte_data = b''.join([struct.pack('f', x) for x in coords])
    byte_data += b''.join([struct.pack('f', w) for w in orientations])
    base64_str = base64.b64encode(byte_data).decode('utf-8')

    json_str = json.dumps({"Class": "kinect", "Data": base64_str}) + "\n"
    client.sendall(json_str.encode('utf-8'))
    client.close()
    print("✅ 1. 发送动作数据成功！")

    # 2. 立刻去连接 14849 等待接收分数 (模拟 Unity 的接收线程)
    print("⏳ 2. 正在连接 14849 端口等待分数回传...")
    recv_client = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    # 稍微睡一下，确保 Python 算完了连过来
    import time
    time.sleep(0.5)

    try:
        recv_client.connect(('127.0.0.1', 14849))
        recv_client.settimeout(3.0)
        data = recv_client.recv(4096)
        if data:
            print("🎉 收到回传数据:", data.decode('utf-8').strip())
    except Exception as e:
        print("❌ 接收失败:", e)
    finally:
        recv_client.close()


if __name__ == '__main__':
    test_full_cycle()