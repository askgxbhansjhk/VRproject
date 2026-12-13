# VRProject
使用前保证kinect和steam vr设备都已经连接上，否则容易遇到报错，VR中的项目可能有很多冗余的地方，可自行抉择是否保留的部分


## 核心文件与介绍
|            Field            |                      Description                       |
| --------------------------- | ------------------------------------------------------ |
| **_Prefabs**                | 核心预制体                                              |
| **_Scripts**                | 核心代码部分                                             |
| **_Scripts/Player**         | 基于steam vr插件的player的更改，调整了移动和交互的部分功能 |
| **_Scripts/Scenes**         | 场景跳转相关代码                                         |
| **_Scripts/Skeleton2DView** | 2D骨骼呈现相关代码，主要用在风险评估的面板中               |
| **_Scripts/SocketWorker**   | 本项目数据通信相关的代码，用Socket通信                    |

## 关于场景
并非所用的场景都有实用意义，相当一部分是用于测试的，实际用于打包的场景与使用的场景如下图所示
![](vx_images/549334021260156.png =647x)

**场景切换**

场景切换目前只在 StartScene 中可以进入到其他的场景，其他的场景只提供了返回StartScene 的按键，切换的具体代码在位置 **_Scripts/Scenes/StartScene** 下，场景切换基于Unity自身的，SceneManager.LoadScene

以加载RULA场景为例：
![](vx_images/396063213286621.png =473x)
按钮触发时进行切换
![](vx_images/191963413279290.png =473x)
因为为了美观效果引入了一个曲面屏幕的效果，基于这个曲面屏幕上的RULAButton位置如图所示。

## 关于角色操控
之前的操作是直接基于 **SteamVR/InteractionSystem/Core/Prefabs/**  下的Player预制体做修改，做成新预制体用在不同需要的场景中。

例：
![](vx_images/474371113260162.png)
PlayerWithButtonB 预制体就是在 Player 预制体的基础上添加了一个按按钮B返回开始场景的代码
![](vx_images/500911213266455.png =473x)

具体 Steam VR 如何动作绑定参考 [Unity VR开发(基于SteamVR 2.0)](https://blog.csdn.net/weixin_45136016/article/details/143684996)

## 关于Socket通信
**_Scripts/SocketWorker/** 下，需要先保证python后端在运行而且 Kinect 连接上，这个 socket 目前是写死的基于 RULA 的各种评分细则来给出分数并得到总结。
本身需要结合预制体 RULAModule 预制体来看

## 关于交互
交互主要集中在两个场景 SPPBScene 和 SupaScene 中。
以 SPPBScene 中的某个测试按钮为例：
![](vx_images/109035713275845.png =473x)
能交互的物品需要先挂载 Interactable ，这里的按钮是按压式的，所以还需要挂载 Hover Button ，这些代码本身都是插件提供的，具体的交互可以参考 **SteamVR\InteractionSystem\Samples** 下的Interactions_Example 示例场景，


## 参考学习的文档
[Unity VR开发(基于SteamVR 2.0)](https://blog.csdn.net/weixin_45136016/article/details/143684996)

基于SteamVR Plugin中的示例可以快速实现很多交互相关的功能[steam vr plugin 官方文档](https://valvesoftware.github.io/steamvr_unity_plugin/)

[Unity官方手册](https://docs.unity.cn/cn/2021.3/Manual/UnityOverview.html)

[Unity3D界面介绍及游戏对象基本操作](https://blog.csdn.net/zzlyw/article/details/54140067?utm_medium=distribute.pc_relevant.none-task-blog-2~default~baidujs_baidulandingword~default-0-54140067-blog-136747498.235%5Ev43%5Epc_blog_bottom_relevance_base2&spm=1001.2101.3001.4242.1&utm_relevant_index=2)