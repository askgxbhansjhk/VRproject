import ctypes
import threading
import time

import cv2
import numpy as np
from PyQt5.QtCore import QTimer
from PyQt5.QtCore import Qt
from PyQt5.QtGui import QImage, QFont
from PyQt5.QtGui import QPixmap
from PyQt5.QtWidgets import QFrame, QVBoxLayout, QLabel
from PyQt5.QtWidgets import QHBoxLayout, QWidget
from pykinect2 import api, runtime
from qfluentwidgets import FluentIcon as FIF, PrimaryPushSettingCard, LineEdit, PushButton, TextEdit, Dialog

from util.constants import *
from core import Predictor, Processor, predictor

from ultralytics import FastSAM
from ultralytics.models.fastsam import FastSAMPrompt

from PyQt5.QtGui import QKeySequence
from PyQt5.QtWidgets import QShortcut, QWidget


class MainInterface(QFrame):
    def __init__(self, signal_manager, parent=None):
        super().__init__()
        self.parent = parent
        self.signal_manager = signal_manager
        self.vbox_layout = QVBoxLayout()
        self.vbox_layout.setAlignment(Qt.AlignTop)
        self.vbox_layout.setContentsMargins(10, 0, 10, 0)
        self.vbox_layout.setSpacing(0)

        # Create a QLabel widget for the logo image
        logo_label = QLabel()

        # Load the logo image using QPixmap
        logo_image = QPixmap("./gui/src/LOGO.png")
        fixed_size = logo_image.scaled(200, 200, Qt.AspectRatioMode.KeepAspectRatio,
                                       Qt.TransformationMode.SmoothTransformation)
        # Set the pixmap of the logo label
        logo_label.setPixmap(fixed_size)
        logo_label.setAlignment(Qt.AlignCenter)

        main_text = QLabel('VHealer: A VR-Driven Medical Rehabilitation and Intelligent Assessment System')
        main_text.setFont(QFont('Microsoft YaHei', 20, 500))
        main_text.setAlignment(Qt.AlignCenter)

        self.startup_card = PrimaryPushSettingCard(
            self.tr('Start'),
            FIF.CARE_RIGHT_SOLID,
            self.tr('VHealer, Start'),
            'Before starting your body rehabilitation and intelligent assessment, '
            'please make sure the VR program we provide is running.',
            self.vbox_layout.widget()
        )

        INTRODUCTION_TEXT = """
        VHealer is an intelligent system designed to help you perform body assessment and rehabilitation training.
        By combining virtual reality technology with the Kinect V2 sensor, we provide a realistic and immersive environment.
        You can experience assessment and rehabilitation training in multiple scenarios, including "Tree of Life",
        "Shopping Supermarket", "Work Intensity Assessment Room", and "Physical Condition Assessment Corridor".

        Using our body assessment module, you can quickly evaluate your physical condition and understand
        work-related major risks. Based on accurate data analysis, we provide precise assessment results
        to help you understand your body condition.

        Through the patient rehabilitation module, we provide personalized rehabilitation training plans based
        on the assessment results. You can perform body training and rehabilitation in a virtual environment
        to restore health and improve physical fitness.

        VHealer is committed to providing you with an intelligent, convenient, and efficient body assessment
        and rehabilitation experience. Through our system, you can enjoy a smarter and deeper human-computer
        interaction, making the assessment and training process faster, more convenient, and more effective.

        Please start your VHealer journey! Let us achieve the goal of health and vitality together.
        """

        SUBTITLE_TEXT = """VHealer is an intelligent virtual reality medical rehabilitation and intelligent assessment system. By combining VR technology with the Kinect V2 sensor, VHealer provides a realistic environment and an immersive experience. It includes a body assessment module and a patient rehabilitation module, which can quickly assess physical condition and provide personalized rehabilitation training plans. VHealer aims to achieve intelligent and immersive body rehabilitation and assessment, bringing users better health and rehabilitation results."""
        intro_label = QLabel(SUBTITLE_TEXT)
        intro_label.setWordWrap(True)
        intro_label.setAlignment(Qt.AlignCenter)
        intro_label.setFont(QFont('Microsoft YaHei', 10))

        # Add the logo label to the layout
        # self.vbox_layout.setAlignment(Qt.AlignCenter)
        self.vbox_layout.addSpacing(50)

        self.vbox_layout.addWidget(logo_label)
        self.vbox_layout.addWidget(main_text)
        self.vbox_layout.addSpacing(20)
        self.vbox_layout.addWidget(intro_label)
        self.vbox_layout.addSpacing(20)
        self.vbox_layout.addWidget(self.startup_card)

        self.startup_card.clicked.connect(self.on_startup)

        self.setLayout(self.vbox_layout)

        self.setObjectName('MainInterface')

        self.shortcut_open = QShortcut(QKeySequence("Ctrl+O"), self)
        self.shortcut_open.activated.connect(self._open_camera)

    def _open_camera(self):
        if self.parent:
            forcast = self.parent.findChild(QWidget, 'ForcastInterface')
            if forcast:
                print("快捷键触发：正在打开摄像头...")
                forcast.start_safeguard('openKinect')


    def on_startup(self):
        if self.startup_card.button.text() == 'Start':
            self.startup_card.button.setText('Stop')
        else:
            self.startup_card.button.setText('Start')
        from net.socket import SocketManager
        from net.server import FlaskServer
        print('Socket Server Running...')
        SocketManager().listen()
        print('Flask Server Running...')
        flask_server = FlaskServer(self.signal_manager['update'])
        flask_server.listen()
        self.parent.set_flask_server(flask_server)


class ForcastInterface(QFrame):
    def __init__(self, signal_manager, parent=None):
        super().__init__()
        self.body_list_ = None
        self.parent = parent
        self.predictor = None
        self.timer = None
        self.signal_manager = signal_manager

        self._kinect = None
        self.body_frame = None
        self.color_frame = None
        self.depth_frame = None
        self.model = None
        self.model_pre = None
        self.copy_kinect_cam = None
        self.body_list = np.array([])

        self.vbox_layout = QVBoxLayout()
        self.vbox_layout.setAlignment(Qt.AlignTop)
        self.vbox_layout.setContentsMargins(10, 0, 10, 0)
        self.vbox_layout.setSpacing(0)

        # Create a QLabel widget for the logo image

        # Load the logo image using QPixmap
        # Set the pixmap of the logo label
        main_text = QLabel('User Safety Assurance Module')
        main_text.setFont(QFont('Microsoft YaHei', 20, 500))
        main_text.setAlignment(Qt.AlignCenter)
        main_text.setStyleSheet("margin-top: 5px; margin-bottom: 5px;")

        # Add the logo label to the layout
        # self.vbox_layout.setAlignment(Qt.AlignCenter)
        self.vbox_layout.addSpacing(5)
        self.vbox_layout.addWidget(main_text)
        self.setLayout(self.vbox_layout)
        self.video_wrapper = QHBoxLayout()
        self.video_wrapper_widget = QWidget()
        self.video_wrapper_widget.setLayout(self.video_wrapper)
        self.video_label = QLabel(self)
        self.video_label.setFixedSize(640, int(640 / (1920 / 1080)))
        self.video_label.setScaledContents(True)
        self.video_label.setStyleSheet('background-color: #6112e411; border-radius: 10px;')
        self.video_label.setAlignment(Qt.AlignCenter)
        self.video_label.setText('Safety monitoring scenario is not currently enabled')
        self.video_label.setFont(QFont('Microsoft YaHei', 15, 100))
        self.video_wrapper.addWidget(self.video_label)

        # 【新增】：在视频上方加一个控制栏
        control_layout = QHBoxLayout()
        self.btn_open = PushButton('启动摄像头', self)
        self.btn_close = PushButton('关闭摄像头', self)

        # 初始状态下，关闭按钮不可点
        self.btn_close.setEnabled(False)

        # 绑定点击事件 (加上 checked=False 防止 PyQt 传参报错)
        self.btn_open.clicked.connect(lambda checked=False: self.start_safeguard('openKinect'))
        self.btn_close.clicked.connect(lambda checked=False: self.start_safeguard('closeKinect'))

        control_layout.addWidget(self.btn_open)
        control_layout.addWidget(self.btn_close)
        control_layout.addStretch(1)  # 把按钮往左边挤

        # 把控制栏和视频框加入主布局（只加一次！）
        self.vbox_layout.addLayout(control_layout)
        self.vbox_layout.addWidget(self.video_wrapper_widget)

        self.lb = QLabel('Objects currently around the user:')
        self.lb.setFont(QFont('Microsoft YaHei', 14, 100))
        self.lb.setStyleSheet("margin-left: 25px; margin-top: 15px; margin-bottom: 20px;")

        self.vbox_layout.addWidget(self.lb)

        hbx_ly = QHBoxLayout()
        label = QLabel('Send message to user:')
        label.setStyleSheet("margin-left: 25px;")
        label.setFont(QFont('Microsoft YaHei', 14, 100))
        hbx_ly.addWidget(label)
        message = LineEdit()
        message.setPlaceholderText('Please enter your message')
        hbx_ly.addWidget(message)
        send_btn = PushButton('Send', self)
        send_btn.setMinimumWidth(100)
        send_btn.setStyleSheet("""
        PushButton {
        margin-right: 35px;
        margin-left: 10px;
        background-color: #0081CF;
        border-radius: 10px;
        color: white;
        text-align: center;
        text-decoration: none;
        height: 32px;
        }
        PushButton:hover {
        background-color: #005f9e;
        }
        PushButton:pressed {
        background-color: #004d7d;
        }
        """)

        def send_btn_invoke():
            if self.parent.flask_server is None:
                Dialog('Error', 'Network service is not enabled', self).show()
                return
            self.parent.flask_server.invoke_message(message.text())

        send_btn.clicked.connect(send_btn_invoke)
        hbx_ly.addWidget(send_btn)

        self.vbox_layout.addLayout(hbx_ly)
        self.local_time = time.time()
        self.setLayout(self.vbox_layout)
        self.signal_manager['update'].connect(self.start_safeguard)
        self.setObjectName('ForcastInterface')

        # 【关键修改】：删掉了原来的 self.start_safeguard('openKinect')
        # 让用户自己点击“启动摄像头”按钮！

    def start_safeguard(self, data):
        if data == 'openKinect':
            # 如果已经在运行，就不要重复启动了
            if self.timer is not None and self.timer.isActive():
                return
            threading.Thread(target=self.start_kinect, daemon=True).start()
            self.timer = QTimer()
            self.timer.timeout.connect(self.update_frame)
            self.timer.start(30)
            self.btn_open.setEnabled(False)  # 开启后禁用“开启”按钮
            self.btn_close.setEnabled(True)

        elif data == 'closeKinect':
            if self.timer is not None:
                self.timer.stop()
            self._kinect = None  # 断开引用
            self.btn_open.setEnabled(True)  # 关闭后禁用“关闭”按钮
            self.btn_close.setEnabled(False)

    def update_frame(self):
        if not self._kinect:
            return

        if self._kinect.has_new_color_frame():
            frame = self._kinect.get_last_color_frame()
            self.color_frame = frame.reshape((1080, 1920, 4))

        if self._kinect.has_new_infrared_frame():
            frame = self._kinect.get_last_infrared_frame()
            frame = frame.reshape(424, 512)
            frame = frame[88:-48, :]
            # minmax
            frame = cv2.resize(frame, (1920, 1080), interpolation=cv2.INTER_NEAREST)

            self.depth_frame = frame

        if self._kinect.has_new_body_frame():
            frame = self._kinect.get_last_body_frame()
            if frame is not None:
                for i in range(0, self._kinect.max_body_count):
                    body = frame.bodies[i]
                    if body.is_tracked and body.joints:
                        joints = body.joints
                        self.body_frame = np.array(
                            [[joints[j].Position.x, joints[j].Position.y, joints[j].Position.z] for j in range(25)])
                        # if self.copy_kinect_cam is None:
                        self.copy_kinect_cam = body.joints

                        self.body_list_ = self._kinect.body_joints_to_color_space(body.joints)

        if self.color_frame is not None:
            # Convert the frame from BGR to RGB
            frame = cv2.cvtColor(self.color_frame, cv2.COLOR_BGR2RGB)
            # frame = cv2.cvtColor(self.depth_frame, cv2.COLOR_GRAY2BGR)
            im_array = None
            mono_2d = None
            if self.model is not None:

                ed = time.time()
                if ed - self.local_time > 0:
                    results = self.model.predict(frame, verbose=False)  # return a list of Results objects
                    #
                    # # Process results list
                    # for result in results:
                    # get detect image
                    # if result.masks is not None:
                    #     masks = result.masks
                    #     mask_raw = masks[0].cpu().data.numpy().transpose(1, 2, 0)
                    #     for mask in masks:
                    #         mask_raw += mask.cpu().data.numpy().transpose(1, 2, 0)
                    #     mono_2d = cv2.resize(mask_raw, (1920, 1080), interpolation=cv2.INTER_NEAREST)
                    #     # sigmoid
                    #     mono_2d = (mono_2d * (self.depth_frame / 500)).astype(np.uint8)
                    #     #     minmax
                    #     mono_2d = (mono_2d - mono_2d.min()) / (mono_2ros((1080, 1920, 3), np.uint8))
                    #                     # just get the mask and the boxes
                    #
                    #
                    #
                    # im_array = result.plot(labels=False, boxes=False)  # plot a BGR numpy array of predictionsd.max() - mono_2d.min()) * 255

                    result = results[0]
                    im_array = result.plot(labels=False,
                                           boxes=False)  # plot a BGR numpy array of predictionsd.max() - mono_2d.min()) * 255

                    # cv2.imshow('mask', mono_2d if mono_2d is not None else np.ze
                    # everything_results = self.model(frame, retina_masks=True, imgsz=1024, conf=0.4, iou=0.9)
                    # # Prepare a Prompt Process object
                    # prompt_process = FastSAMPrompt(frame, everything_results)
                    # # Text prompt
                    # self.local_time = time.time()
                    # result = prompt_process.text_prompt(text='book')[0]
                    # # prompt_process.plot(annotations=ann, output='./')
                    # # result = everything_results[0]
                    #
                    mono = list(set([YOLO_CLASSIFICATION_DICT[x.cls.cpu().numpy().tolist()[0]] for x in result.boxes]))
                    # mono = []
                    # im_array_mask = result.masks.data.cpu().numpy()[0].astype(np.uint8)
                    # im_array_mask = cv2.cvtColor(im_array_mask, cv2.COLOR_GRAY2BGR)
                    # # change the color
                    # _im_mask = np.ones((1080, 1920, 3), np.uint8)
                    # im_array_mask[im_array_mask == 1] = 255
                    # # mix the mask with the frame
                    # im_array = cv2.addWeighted(frame, 0.5, im_array_mask, 0.5, 0)
                    # im_array[im_array_mask == 0] *= 2
                    # im_array = im_array.astype(np.uint8)

                    # im_array = result.plot(labels=False, boxes=False)

                    self.lb.setText('Objects currently around the user: ' + ', '.join(mono))
                    self.local_time = time.time()
            else:
                im_array = frame

            if self.body_frame is not None and self.predictor is not None:
                self.__inspect_body(self.body_frame)
                if self.body_list.shape[0] == 50:
                    pre_process = list(Processor.preprocess(self.body_list))

                    # Debug
                    # motion0 = pre_process[0]
                    # from core.predictor import draw_motion_trace, bone_h36m
                    # # draw_motion_trace(motion0, bone_h36m, 0.2)

                    pre_process[0] = self.predictor.predict(pre_process[0])

                    post_process = Processor.postprocess(*pre_process)
                    afterward = post_process[2]

                    body_2d_img = np.zeros((1080, 1920, 3), np.uint8)

                    # afterward = (afterward-self.body_list[-1])/3+self.body_list[-1]
                    # afterward = self.body_list[-1]

                    # print('123213123123')

                    for i in range(25):
                        x, y, z = afterward[i]
                        self.copy_kinect_cam[i].Position.x = x
                        self.copy_kinect_cam[i].Position.y = y
                        self.copy_kinect_cam[i].Position.z = z

                    joints = self._kinect.body_joints_to_color_space(self.copy_kinect_cam)
                    # v = [(i.x, i.y) for i in joints]
                    # t = np.array(list(filter(lambda x: x[0] > 0, v)))
                    pos_arr = []
                    prr_arr = []
                    for lm in self.body_list_:
                        # center = lm.astype(np.uint8).tolist()
                        # print(center)
                        pos = (int(lm.x) if lm.x > 0 else 0, int(lm.y) if lm.y > 0 else 0)
                        prr_arr.append(pos)

                    for lm in joints:
                        # center = lm.astype(np.uint8).tolist()
                        # print(center)
                        # #2A8EAC
                        pos = (int(lm.x) if lm.x > 0 else 0, int(lm.y) if lm.y > 0 else 0)
                        pos_arr.append(pos)

                    self.draw_bone(im_array, pos_arr, color=(255, 111, 145))
                    self.draw_bone(im_array, prr_arr, color=(0, 201, 167))

                    self.draw_bone(body_2d_img, prr_arr, color=(255, 255, 255))
                    # body_2d_img = cv2.cvtColor(body_2d_img, cv2.COLOR_BGR2GRAY)

                    # danger_index = cv2.bitwise_and(mono_2d, body_2d_img)
                    # cv2.imshow('danger', danger_index)

                    for lm in prr_arr:
                        cv2.circle(im_array, lm, 10, (79, 251, 223), -1)

                    # print(t.shape)
                    # for pr in self.body_list_:
                    #     center = [int(pr.x), int(pr.y)]
                    #     cv2.circle(im_array, center, 10, (255, 0, 0))
                    # self.body_list = np.array([])
            dt = im_array.data if im_array is not None else frame.data
            # st = frame.data
            image = QImage(
                dt,
                frame.shape[1], frame.shape[0], QImage.Format_RGB888
            )
            # Create a QPixmap from the QImage
            pixmap = QPixmap.fromImage(image)

            # Set the pixmap to the video label
            self.video_label.setPixmap(pixmap.scaled(
                self.video_label.size(), Qt.KeepAspectRatio, Qt.SmoothTransformation
            ))

    def draw_bone(self, image, joints, color=(255, 0, 0)):
        BONES_KINECT = predictor.bone_kinect

        for bone in BONES_KINECT:
            if joints[bone[0]][0] == 0 or joints[bone[1]][0] == 0:
                continue
            cv2.line(image, joints[bone[0]], joints[bone[1]], color=color, thickness=10)

    def __inspect_body(self, body):
        body = body.reshape((1, 25, 3))
        if self.body_list.shape[0] == 0:
            self.body_list = body
        else:
            self.body_list = np.vstack((self.body_list, body))

        if self.body_list.shape[0] > 50:
            self.body_list = self.body_list[1:, :, :]

    def start_kinect(self):
        self._kinect = runtime.PyKinectRuntime(
            api.FrameSourceTypes_Color | api.FrameSourceTypes_Infrared | api.FrameSourceTypes_Body
        )

        # Create a new YOLO model from scratch
        from ultralytics import YOLO
        self.model = YOLO('./model/yolov9c-seg.pt', verbose=False)
        # self.model = FastSAM('./model/FastSAM-s.pt')
        # Prediction model
        self.predictor = Predictor('./model/model-vhealer-0.onnx')

    def draw_color_frame(self, frame, target_surface):
        target_surface.lock()
        address = self._kinect.surface_as_array(target_surface.get_buffer())
        ctypes.memmove(address, frame.ctypes.data, frame.size)
        del address
        target_surface.unlock()


class DebugInterface(QFrame):
    def __init__(self):
        super().__init__()
        self.vbox_layout = QVBoxLayout()
        self.vbox_layout.setAlignment(Qt.AlignTop)
        self.vbox_layout.setContentsMargins(10, 0, 10, 0)
        self.vbox_layout.setSpacing(0)

        # Create a QLabel widget for the logo image

        # Load the logo image using QPixmap
        # Set the pixmap of the logo label
        main_text = QLabel('Debug Interface')
        main_text.setFont(QFont('Microsoft YaHei', 20, 500))
        main_text.setAlignment(Qt.AlignCenter)
        main_text.setStyleSheet("margin-top: 5px; margin-bottom: 5px;")

        # Add the logo label to the layout
        # self.vbox_layout.setAlignment(Qt.AlignCenter)
        self.vbox_layout.addSpacing(5)
        self.vbox_layout.addWidget(main_text)

        self.debug_log_box = TextEdit()
        self.debug_log_box.setPlaceholderText('Debug Log')
        self.debug_log_box.setReadOnly(True)
        self.debug_log_box.setStyleSheet('border-radius: 10px;')
        self.vbox_layout.addWidget(self.debug_log_box)

        self.setLayout(self.vbox_layout)
        self.setObjectName('DebugInterface')