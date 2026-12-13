# CDC2024-Backend


* To Start, you only need to simply run `main.py`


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
