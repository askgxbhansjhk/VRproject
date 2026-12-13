import numpy as np


class RULA_Table:
    @staticmethod
    def RULA_A(score):
        RULA_table_A = np.array([[1, 2, 2, 2, 2, 3, 3, 3],
                                 [2, 2, 2, 2, 3, 3, 3, 3],
                                 [2, 3, 3, 3, 3, 3, 4, 4],
                                 [2, 3, 3, 3, 3, 4, 4, 4],
                                 [3, 3, 3, 3, 3, 4, 4, 4],
                                 [3, 4, 4, 4, 4, 4, 5, 5],
                                 [3, 3, 4, 4, 4, 4, 5, 5],
                                 [3, 4, 4, 4, 4, 4, 5, 5],
                                 [4, 4, 4, 4, 4, 5, 5, 5],
                                 [4, 4, 4, 4, 4, 5, 5, 5],
                                 [4, 4, 4, 4, 4, 5, 5, 5],
                                 [4, 4, 4, 5, 5, 5, 6, 6],
                                 [5, 5, 5, 5, 5, 6, 6, 7],
                                 [5, 6, 6, 6, 6, 7, 7, 7],
                                 [6, 6, 6, 7, 7, 7, 7, 8],
                                 [7, 7, 7, 7, 7, 8, 8, 9],
                                 [8, 8, 8, 8, 8, 9, 9, 9],
                                 [9, 9, 9, 9, 9, 9, 9, 9]])
        RULA_table_A = RULA_table_A.reshape(6, 3, 4, 2)
        score['Table_A'] = RULA_table_A[score['Upper_Arm_Score'] - 1, score['Lower_Arm_Score'] - 1,
                                        score['Wrist_Score'] - 1, score['Wrist_Twist_Score'] - 1]
        return score['Table_A']

    @staticmethod
    def RULA_B(score):
        RULA_table_B = np.array([1, 3, 2, 3, 3, 4, 5, 5, 6, 6, 7, 7,
                                 2, 3, 2, 3, 4, 5, 5, 5, 6, 7, 7, 7,
                                 3, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 7,
                                 5, 5, 5, 6, 6, 7, 7, 7, 7, 7, 8, 8,
                                 7, 7, 7, 7, 7, 8, 8, 8, 8, 8, 8, 8,
                                 8, 8, 8, 8, 8, 8, 8, 9, 9, 9, 9, 9])
        RULA_table_B = RULA_table_B.reshape(6, 6, 2)
        score['Table_B'] = RULA_table_B[
            score['Neck_Posture_Score'] - 1, score['Trunk_Posture_Score'] - 1, score['Legs_Score'] - 1]
        return score['Table_B']

    @staticmethod
    def RULA_C(score):
        RULA_table_C = np.array([1, 2, 3, 3, 4, 5, 5,
                                 2, 2, 3, 4, 4, 5, 5,
                                 3, 3, 3, 4, 4, 5, 5,
                                 3, 3, 3, 4, 5, 6, 6,
                                 4, 4, 4, 5, 6, 7, 7,
                                 4, 4, 5, 6, 6, 7, 7,
                                 5, 5, 6, 6, 7, 7, 7,
                                 5, 5, 6, 7, 7, 7, 7])
        RULA_table_C = RULA_table_C.reshape(7, 8)
        if score['Wrist/Arm_Score'] >= 8:
            score['Wrist/Arm_Score'] = 8
        if score['Neck_Trunk_Leg_Score'] >= 7:
            score['Neck_Trunk_Leg_Score'] = 7

        return RULA_table_C[score['Wrist/Arm_Score'] - 1, score['Neck_Trunk_Leg_Score'] - 1]
