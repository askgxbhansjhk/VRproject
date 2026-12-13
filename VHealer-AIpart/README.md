# CDC2024-Backend


* To Start, you only need to simply run `main.py`

## 骨架动作比对（compare/）

`data/Skeleton` 里的 UTD-MHAD 标准保龄球数据已做成可比对的标准模板：实时 Kinect
骨架经关节映射、去平移/朝向/尺度、DTW 对齐后，输出相似度、逐关节偏差（cm）、
最接近的标准示范与偏差部位。详见 [compare/README.md](compare/README.md)。

```powershell
python -m scripts.build_bowling_template      # 建模板
python -m scripts.demo_bowling                # 回放演示：把标准录制伪装成实时采集
python -m scripts.compare_bowling_demo        # 留一验证 + 示例报告
python -m scripts.test_compare_switch         # 验证 CompareStart / CompareStop 开关
python -m scripts.test_vr_bridge              # 验证 VR 侧 HTTP 接口
python -m scripts.kinect_demo                 # 只用 Kinect 的现场演示
python -m scripts.compare_live_record --input recordings/rep1.npy
```


## Interface Explanation

We generally define our interface on `util/dispatcher.py` by classifying the request with Field `_class`.

The data flow has been defined with a universal form, known as *JSON* :

| Field    | Description                  |
|----------|------------------------------|
| Class    | The kind of the data         |
| Data     | The detailed data...         |

The `Dispatcher` class in `util/dispatcher.py` provides the functionality to handle different types of requests. It takes in a `_class` parameter and `_data` parameter in its `dispatch` method. 

Here's a breakdown of what the `dispatch` method does based on the `_class` value:

| `_class`          | Description                                                                                                                                                                                                                              |
|-------------------|------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| 'kinect'          | Processes data related to the Kinect device. It updates the Kinect object with the provided data using `self.kinect.update(src=_data)`. It then sends back the RULA score and the latest joint angle to the client socket using `self.client_socket.sendData()`.                                 |
| 'SettingChange'   | Decodes the `_data` using base64 decoding and converts it to a dictionary object. It then uses the `config_manager` to set the configuration value based on the received setting. It prints the updated setting.                                                                             |
| 'InitSetting'     | Retrieves the current configuration from the `config_manager` and sends it back to the client socket using `self.client_socket.sendData()`. It also prints the current configuration.                                                     |

**Note:** Make sure to use the correct `_class` and provide the appropriate `_data` when making requests to the `Dispatcher` class.

Please update the documentation accordingly.
