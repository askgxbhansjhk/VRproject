/*
 WiFi Web Server LED Blink

 A simple web server that lets you blink an LED via the web.
 This sketch will print the IP address of your WiFi Shield (once connected)
 to the Serial monitor. From there, you can open that address in a web browser
 to turn on and off the LED on pin 5.

 If the IP address of your shield is yourAddress:
 http://yourAddress/H turns the LED on
 http://yourAddress/L turns it off

 This example is written for a network using WPA2 encryption. For insecure
 WEP or WPA, change the Wifi.begin() call and use Wifi.setMinSecurity() accordingly.

 Circuit:
 * WiFi shield attached
 * LED attached to pin 5

 created for arduino 25 Nov 2012
 by Tom Igoe

ported for sparkfun esp32 
31.01.2017 by Jan Hendrik Berlin
 
 */

#include "USBCDC.h"
#include "esp32-hal.h"
#include <Arduino.h>
#include <WiFi.h>
#include <WiFiMulti.h>

#include <HTTPClient.h>

#define LED 21
#define MINE_RX 9
#define MINE_TX 10

// Define the GPIO pin 

//采集功能
#define COLL_ON   0x8a
#define COLL_OFF  0x88

//体检功能
#define ME_ON     0x8a
#define ME_OFF    0x8c

// Define the Serial port
HardwareSerial my_Serial(1);

// Define the data structure
typedef struct{
  uint8_t head = 0xFF;       //帧头
  int8_t ac_data[64]; //心跳波形数据
  uint8_t heartrate;
  uint8_t spo2;       //血氧饱和度
  uint8_t bk;         //微循环
  uint8_t rsv[8];     //保留数据
  uint8_t sdnn;        //心脏变异性（？）
  uint8_t rmssd;
  uint8_t nn50;
  uint8_t pnn50;
  uint8_t rra[6];
  uint8_t rsv2[2];
}RT_PACK;

// Define the SSID and Password of your WiFi network
const char* ssid     = "キラメイ";
const char* password = "SZUEA2023";

RT_PACK rt_pack;
WiFiClient client;
void info(String msg);

void setup()
{
  
  Serial.begin(115200);
  pinMode(21, OUTPUT);      // set the LED pin mode
  info("Welcome to Use Health Status Sampling Component.");

  info("Starting HSSC component.");
  my_Serial.setPins(MINE_RX, MINE_TX);
  my_Serial.begin(38400);
  delay(1000);
  // Open HSSC serial port
  while(!my_Serial.availableForWrite());
  my_Serial.write(COLL_ON);
  // while(!my_Serial.availableForWrite());
  // my_Serial.write(ME_ON);

  // We start by connecting to a WiFi network

  info("Now connecting to WiFi network.");
  Serial.print("Connecting to ");
  Serial.print(ssid);
  WiFi.begin(ssid, password);

  while (WiFi.status() != WL_CONNECTED) {
      delay(500);
      Serial.print(".");
  }

  Serial.println("");
  info("WiFi connected.");
  Serial.println("IP address: ");
  Serial.println(WiFi.localIP());
  
}



void loop() {
  Serial.print("[HTTP] begin...\n");
  if (client.connect("172.31.100.86", 14850)) {  // HTTPS
    Serial.print("[HTTPS] POST...\n");


  static char* ptr = (char*)&rt_pack;
  if(my_Serial.read() == 0xFF) {
    for(int i = 1; i < sizeof(rt_pack); i++) {
      while(!my_Serial.available());
      ptr[i] = my_Serial.read();
    }

  }

    RT_PACK *_rt_pack = &rt_pack;

    String payload = "{\"Class\": \"HSSC\",\"Data\": {";
    payload += "\"ac_data\": [";
    for (int i = 0; i < 64; i++) {
      payload += String(_rt_pack->ac_data[i]);
      if (i < 63) {
        payload += ",";
      }
    }
    payload += "],";
    payload += "\"spo2\": " + String(_rt_pack->spo2) + ",";
    payload += "\"bk\": " + String(_rt_pack->bk) + ",";
    payload += "\"heartrate\": " + String(_rt_pack->heartrate) + ",";
    payload += "\"rsv\": [";
    for (int i = 0; i < 8; i++) {
      payload += String(_rt_pack->rsv[i]);
      if (i < 7) {
        payload += ",";
      }
    }
    payload += "]}}";

    // 设置请求头
    client.println("POST / HTTP/1.1");
    client.println("Host: 172.31.100.86:14850");
    client.println("Content-Type: application/json"); // 设置Content-Type为application/json
    client.print("Content-Length: ");
    client.println(payload.length());
    client.println();
    client.println(payload);

    Serial.println(payload);
    payload = "";


    // 等待服务器响应
    // delay(100);

    // 读取和处理响应
    // while (client.available()) {
    //   String line = client.readStringUntil('\r');
    //   Serial.print(line);
    // }
  } else {
    Serial.printf("[HTTP] Unable to connect\n");
  }

  client.stop();

  Serial.println();
  Serial.println("Waiting 10s before the next round...");
  delay(1280);
}

void info(String msg) {
    // Time and info
    Serial.print("[INFO:");
    Serial.print(millis());
    Serial.print("] ");
    Serial.println(msg);
}

