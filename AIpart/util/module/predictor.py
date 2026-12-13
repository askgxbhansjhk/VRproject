import numpy as np


def draw_motion_trace(
        motion: np.ndarray, bones: np.ndarray, frame_rate=1 / 24, loop=False
):
    import matplotlib.pyplot as plt

    fig = plt.figure()
    ax = fig.add_subplot(111, projection="3d")

    plt.ion()

    idx = 0
    while True:
        ax.clear()

        ax.set_xlabel("X")
        ax.set_ylabel("Y")
        ax.set_zlabel("Z")

        pose3d = motion[idx]

        # pose_3d: [node_index, xyz]
        ax.scatter(pose3d[:, 0], pose3d[:, 1], pose3d[:, 2], c="r")
        # WARNING unused (and meaningless) points will also be drawed

        # draw bones
        for j1, j2 in bones:
            ax.plot(
                [pose3d[j1, 0], pose3d[j2, 0]],
                [pose3d[j1, 1], pose3d[j2, 1]],
                [pose3d[j1, 2], pose3d[j2, 2]],
            )
        # TODO rewrite it using moderngl ?

        plt.pause(frame_rate)

        # Set loop mode. Loop mode needs manual ctrl-c for kill the program.
        idx += 1
        if idx == len(motion):
            if loop:
                idx = 0
            else:
                break

    plt.ioff()
    plt.show()

    plt.close()


class Processor:
    @classmethod
    def preprocess(cls, motion: np.ndarray):
        # TODO flat2motion may not needed in senario of using stream format data
        # motion, last_pose = cls.flat2motion(motion)
        last_pose = motion[-1]
        return *cls.transform_k2h(cls.map_k2h(motion)
                                  ), last_pose

    @staticmethod
    def flat2motion(motion: np.ndarray):
        """This method adjusts array dimmensions to fit data into [frame, joint, 3d-coord] format"""
        motion = motion.reshape(-1, 3, 25).transpose(0, 2, 1)
        return motion, motion[-1]

    @staticmethod
    def map_k2h(motion: np.ndarray):
        """This method maps kinect skeleton to human3.6m skeleton. Those unused remain uninitialized"""

        # create tensor in format of human3.6
        num_frame = motion.shape[0]
        motion2 = np.zeros((num_frame, 32, 3))

        # mapping
        motion2[:, joint_map_k2h[:, 1]] = motion[:, joint_map_k2h[:, 0]]
        return motion2

    @staticmethod
    def transform_k2h(motion: np.ndarray):
        """This method transforms kinect system coord to human3.6m system coord"""
        # flip x and z
        motion[:, :, (0, 2)] = -motion[:, :, (0, 2)]

        # get bias and set spine coord
        bias = motion[:, 0:1].copy()
        motion -= bias

        # scale skeleton
        motion *= scale_factor

        return motion.astype(np.float32), bias[-1]

    @staticmethod
    def transform_h2k(motion: np.ndarray, bias: np.ndarray):
        """This method transforms human3.6m system coord to kinect system coord"""
        # scale skeleton
        motion /= scale_factor

        # set spine coord
        motion += bias

        # flip x and z
        motion[:, :, (0, 2)] = -motion[:, :, (0, 2)]

        return motion

    @staticmethod
    def map_h2k(motion: np.ndarray, last_pose: np.ndarray):
        """This method maps human3.6m skeleton to kinect skeleton. Those unused remain zeros.
        human3.6 has its spine base fixed , so we use base_motion to determine the spine base position.
        """

        # create tensor in format of human3.6
        frame_num = motion.shape[0]
        motion2 = np.zeros((frame_num, 25, 3))

        # mapping
        motion2[:, joint_map_k2h[:, 0]] = motion[:, joint_map_k2h[:, 1]]
        motion2[:, joint_unuse_kinect] = last_pose[joint_unuse_kinect]

        return motion2

    @classmethod
    def postprocess(cls, motion: np.ndarray, bias: np.ndarray, last_pose: np.ndarray):
        return cls.map_h2k(cls.transform_h2k(motion, bias), last_pose)


class Predictor:
    def __init__(self, path) -> None:
        import onnxruntime as ort

        self.session = ort.InferenceSession(path)

    def predict(self, motion: np.ndarray, num_frame: int = 10):
        """Input should be full human3.6m format(including unused), and output will be in the same format."""
        # cut off frames
        motion = motion[-50:]

        # cut off used joints
        motion = motion[:, joint_use_h36m]

        # flatten spacial dimmension
        motion = motion.reshape(1, 50, -1)

        re = np.zeros((1, 0, motion.shape[2]))
        for _ in range(0, num_frame, 10):
            pred: np.ndarray = self.session.run(None, {"input": motion})[0]

            re = np.concatenate((re, pred), axis=1)
            motion = np.concatenate((motion[:, 10:], pred), axis=1)

        re = re[:, :num_frame].reshape(num_frame, -1, 3)

        # remap to full human3.6 format
        motion2 = np.zeros((num_frame, 33, 3))

        motion2[:, joint_map_h36m_use[:, 1]] = re[:, joint_map_h36m_use[:, 0]]

        return motion2


class Receiver:
    @staticmethod
    def from_file(path):
        return np.loadtxt(path, delimiter=",")

    def from_stream(cls, *args, **kwargs): ...


def run_example():
    # set onnx model path
    path = "dataset/model-vheal-0.onnx"
    # initialize predictor
    p = Predictor(path)

    # set data source, stream input isn't implemented yet
    path = "dataset/data.txt"
    # read motion data
    motion = Receiver.from_file(path)

    # data pre-process
    motion, bias, last_pose = Processor.preprocess(motion)

    # predict
    pred = p.predict(motion, 20)

    # data post-process
    return Processor.postprocess(pred, bias, last_pose)

    # draw trace
    # draw_motion_trace(re, bone_kinect, 0.2)


def test_01():
    path = "../model/model-vheal-0.onnx"
    p = Predictor(path)

    path = "../dataset/data.txt"
    motion = Receiver.from_file(path)

    # moiton2, _ = Processor.flat2motion(motion)
    # draw_motion_trace(moiton2[-1:], bone_kinect, 0.2)

    # Processor(motion) can't be implemented as a class method, so use preprocess instead
    motion, bias, last_pose = Processor.preprocess(motion)

    pred = p.predict(motion, 20)

    # print(motion.shape)
    # print(pred)
    # print(pred.shape)

    # draw_motion_trace_h36m(motion[-10:], 0.2)
    # print("Now Predicted")
    # draw_motion_trace_h36m(pred, bone_h36m, 0.2)

    re = Processor.postprocess(pred, bias, last_pose)
    draw_motion_trace(re, bone_kinect, 0.2)


scale_factor = 0.886

joint_map_k2h = np.array(
    [
        (0, 0),  # spine base, remove later
        (1, 12),
        (2, 14),
        (3, 15),
        (4, 17),
        (5, 18),
        (6, 19),
        (8, 25),
        (9, 26),
        (10, 27),
        (13, 2),
        (14, 3),
        (15, 4),
        (17, 7),
        (18, 8),
        (19, 9),
        (20, 13),
        (21, 22),
        (22, 21),
        (23, 30),
        (24, 29),
    ]
)

joint_use_h36m = [
    2,  # 0
    3,  # 1
    4,  # 2
    7,  # 3
    8,  # 4
    9,  # 5
    12,  # 6
    13,  # 7
    14,  # 8
    15,  # 9
    17,  # 10
    18,  # 11
    19,  # 12
    21,  # 13
    22,  # 14
    25,  # 15
    26,  # 16
    27,  # 17
    29,  # 18
    30,  # 19
]

joint_unuse_kinect = [0, 12, 16]

joint_map_h36m_use = np.array(
    (
        np.arange(len(joint_use_h36m)),
        np.asanyarray(joint_use_h36m),
    )
).transpose()

bone_h36m = np.array(
    [
        # [0, 1],
        # [1, 2],
        [2, 3],
        [3, 4],
        # [4, 5],  # left leg
        # [0, 6],
        # [6, 7],
        [7, 8],
        [8, 9],
        # [9, 10],  # right leg
        # [0, 12],
        [12, 13],
        [13, 14],
        [14, 15],  # spine to head
        [13, 17],
        [17, 18],
        [18, 19],
        [19, 21],  # inner hand
        [19, 22],  # left arm
        [13, 25],
        [25, 26],
        [26, 27],
        [27, 29],  # inner hand
        [27, 30],  # right arm
    ]
)

bone_kinect = np.array(
    [
        [0, 12],
        [12, 13],
        [13, 14],
        [14, 15],  # left leg
        [0, 16],
        [16, 17],
        [17, 18],
        [18, 19],  # right leg
        [0, 1],
        [1, 20],
        [20, 2],
        [2, 3],  # spine to head
        [20, 4],
        [4, 5],
        [5, 6],
        # [6, 7],
        [6, 21],  # outer
        [6, 22],  # left arm
        [20, 8],
        [8, 9],
        [9, 10],
        # [10, 11],
        [10, 23],  # outer
        [10, 24],  # right arm
    ]
)

if __name__ == "__main__":
    test_01()