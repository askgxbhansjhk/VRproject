# 相关环境配置

以下给出基本的环境。

## VR部分环境

**Unity Hub 、 Unity Editor 2022.3.17f1c1**

## AI部分环境

**请配置Anaconda 环境，在环境中执行：**

```shell
pip/conda install -r requirements.txt
```

**Python版本：基本无限制，我这边是3.11.5**

## 嵌入式部分环境

**Arduino IDE、内部选择ESP32S3的Board**

**记得选择对应的板子的固件，然后烧写程序，相关步骤可以上Pico板子官网**

## PyKinect_Customed

**这一部分是解决Python无法使用Kinect而设计的代码。AI部分源码的部分需要用到这里的修改，具体查看对应部分的README**

[KinectSDK](https://www.microsoft.com/en-us/download/details.aspx?id=44561)