using System;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using SocketWorker;
using TMPro;
using UnityEngine;
using Valve.Newtonsoft.Json;

namespace _Scripts
{
    public class HsscModule : MonoBehaviour
    {
        private TcpClient _tcpClient;

        public GameObject pulse;
        public GameObject oxy;
        public GameObject message;
        public GameObject messagePanel;

        private TextMeshProUGUI textMeshProUGUI;
        private TextMeshProUGUI textMeshProUGUI1;
        private TextMeshProUGUI textMeshProUGUI2;

        // 单例模式
        public static HsscModule Instance { get; private set; }

        private int HeartRate { set; get; }
        private int Oxygen { set; get; }
        public List<int> WavData { set; get; } = new(64);
        private Boolean MessagePanelActive { set; get; }
        private string Message { set; get; } = "";

        // Start is called before the first frame update
        private void Start()
        {
            textMeshProUGUI1 = oxy.GetComponent<TextMeshProUGUI>();
            textMeshProUGUI = pulse.GetComponent<TextMeshProUGUI>();

            for (int i = 0; i < WavData.Capacity; i++)
            {
                WavData.Add(0);
                Debug.Log(WavData[i]);
            }
        }

        void Awake()
        {
            Instance = this;
            textMeshProUGUI2 = message.GetComponent<TextMeshProUGUI>();
            _tcpClient = new TcpClient();
            Connect();
        }

        private void Connect()
        {
            start_method_thread();
        }

        private void start_method_thread()
        {
            new Thread(() =>
            {
                while (true)
                {
                    StartClient("/hssc");
                    StartClient("/message");
                }
            }).Start();
        }

        void StartClient(String loc)
        {
            _tcpClient = new TcpClient
            {
                ReceiveTimeout = 1000
            };
            try
            {
                var stream = HttpRequest(out var responseBuilder, loc);

                var response = responseBuilder.ToString();
                var json = response.Split("\r\n\r\n")[1];

                #region Json Parser

                var jsonObject = JsonConvert.DeserializeObject<Response>(json);
                if (jsonObject.Class == "HSSC")
                {
                    var _jsonObject = JsonConvert.DeserializeObject<HSSCResponse>(json);
                    var Data = _jsonObject.Data;
                    Oxygen = Data.spo2;
                    HeartRate = Data.heartrate;
                    WavData = Data.ac_data;
                }
                else if (jsonObject.Class == "Message")
                {
                    var _jsonObject = JsonConvert.DeserializeObject<MessageResponse>(json);
                    var Data = _jsonObject.Data;
                    MessagePanelActive = (Data != "NULL");
                    Message = Data;
                }

                #endregion

                stream.Close();
            }
            catch (Exception e)
            {
                Debug.Log("Error" + e.Message);
                // _tcpClient.Close();
            }
        }

        private NetworkStream HttpRequest(out StringBuilder responseBuilder, String loc)
        {
            _tcpClient.Connect("172.31.100.86", 14850);
            // post
            var stream = _tcpClient.GetStream();
            // 构建HTTP GET请求
            var request = "GET " + loc + " HTTP/1.1\r\n" +
                          "Host: 172.31.100.86\r\n" +
                          "Connection: close\r\n\r\n" +
                          "Content-Type: application/json\r\n";

            // 将请求数据转换为字节数组
            var requestData = Encoding.UTF8.GetBytes(request);
            // 发送请求数据
            stream.Write(requestData, 0, requestData.Length);


            responseBuilder = new StringBuilder();
            var buffer = new byte[1024];
            int bytesRead;

            do
            {
                bytesRead = stream.Read(buffer, 0, buffer.Length);
                responseBuilder.Append(Encoding.UTF8.GetString(buffer, 0, bytesRead));
            } while (bytesRead > 0);

            return stream;
        }

        // Update is called once per frame
        void Update()
        {
            textMeshProUGUI.text = HeartRate.ToString();
            textMeshProUGUI1.text = Oxygen.ToString();
            messagePanel.SetActive(MessagePanelActive);
            textMeshProUGUI2.text = Message;
        }
    }

    internal class MessageResponse
    {
        public string Class { get; set; }
        public string Data { get; set; }
    }
}