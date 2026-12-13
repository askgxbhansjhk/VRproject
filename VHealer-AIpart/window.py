import sys

from PyQt5.QtCore import Qt, pyqtSignal
from gui.components import *
from PyQt5.QtGui import QIcon
from PyQt5.QtWidgets import QApplication
from qfluentwidgets import FluentIcon as FIF
from qfluentwidgets import (
    MSFluentWindow
)


class Signal_Manager:
    def __init__(self):
        self.signals = {}

    def add_signal(self, name, signal):
        self.signals[name] = signal

    def get_signal(self, name):
        return self.signals[name]

    def __getitem__(self, item):
        return self.signals[item]


class MainWindow(MSFluentWindow):
    update_signal = pyqtSignal(str)
    object_signal = pyqtSignal(str)

    def __init__(self):
        super().__init__()
        # set icon
        self.flask_server = None
        icon = QIcon('./gui/src/LOGO.png')  # Replace 'path_to_icon_image' with the actual path to your icon image
        self.setWindowIcon(icon)
        self.setWindowTitle('VHealer: 虚拟现实驱动的医疗康复和机能评估系统')
        self.setFixedSize(800, 600)
        self.show()

        self.signal_manager = Signal_Manager()
        self.setup_signals()

        self.addSubInterface(interface=MainInterface(self.signal_manager, parent=self), icon=FIF.HOME, text='主页')
        self.addSubInterface(interface=ForcastInterface(self.signal_manager, parent=self), icon=FIF.CAMERA, text='安保')

        # debugInterface = DebugInterface()
        # sys.stdout = debugInterface.debug_redirector python -u -m scripts.kinect_reader --seconds 40
        # self.addSubInterface(interface=debugInterface, icon=FIF.DEVELOPER_TOOLS, text='调试')

        self.show()

    def setup_signals(self):
        self.signal_manager.add_signal('update', self.update_signal)
        self.signal_manager.add_signal('object', self.object_signal)

    def set_flask_server(self, server):
        self.flask_server = server


if __name__ == '__main__':
    QApplication.setHighDpiScaleFactorRoundingPolicy(Qt.HighDpiScaleFactorRoundingPolicy.PassThrough)
    QApplication.setAttribute(Qt.AA_EnableHighDpiScaling)
    QApplication.setAttribute(Qt.AA_UseHighDpiPixmaps)

    app = QApplication(sys.argv)

    w = MainWindow()

    # 聚焦窗口
    w.setFocus(True)
    w.show()
    app.exec_()
