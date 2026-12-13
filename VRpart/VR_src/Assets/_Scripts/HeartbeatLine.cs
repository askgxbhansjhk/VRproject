using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using XCharts.Runtime;
using _Scripts;

public class HeartbeatLine : MonoBehaviour
{
    LineChart chart;

    private string lineName_1 = "Line_1";
    private int maxCache = 64;

    private void Start()
    {
        chart = GetComponentInChildren<LineChart>();
        // set line style
        chart.ClearSerieData();
        chart.AddSerie<Line>(lineName_1);
        chart.GetSerie<Line>(0).lineStyle.color = Color.white;
        chart.GetSerie<Line>(0).lineStyle.width = 5;
        chart.GetSerie<Serie>(0).symbol.type = SymbolType.None;
        // chart.GetSerie<>(0).


        chart.SetMaxCache(maxCache);
        UpadateChart();
        StartCoroutine(IE_DisShow());
    }

    IEnumerator IE_DisShow()
    {
        yield return null;
        chart.EnsureChartComponent<YAxis>().show = false;
    }

    private void GetHeartbeatData()
    {
    }

    private void UpadateChart()
    {
        StartCoroutine(IE_UpadateChart());
        //chart.AddData(lineName_1, Random.Range(10, 20));
    }

    IEnumerator IE_UpadateChart()
    {
        while (true)
        {
            var origin = HsscModule.Instance.WavData;
            // 转换成Double
            List<double> data = new List<double>();
            origin.ForEach(item => data.Add(item));
            foreach (var item in data)
            {
                chart.AddData(lineName_1, item);
            }

            //chart.AddData(lineName_1, data);


            yield return new WaitForSeconds(0.3f);
        }
    }
}