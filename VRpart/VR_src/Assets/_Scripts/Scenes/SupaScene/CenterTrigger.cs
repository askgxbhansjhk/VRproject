using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;


public class CenterTrigger : MonoBehaviour
{
    //public LayerMask triggerLayer; // 
    public float radius = 0.3f;
    public bool gizmosActive = false;
    private int point = 0;
    public TextMeshProUGUI CenterText;
    private int foodCount = 0;
    private int detectCount = 0;

    private void Awake()
    {
        CenterText = GameObject.Find("CenterText").GetComponent<TextMeshProUGUI>();
    }

    void Update()
    {
        Collider[] colliders = Physics.OverlapSphere(transform.position, radius);
        foreach (Collider collider in colliders)
        {
            if (collider.CompareTag("Food_3") || collider.CompareTag("Food_2") || collider.CompareTag("Food_1"))
            {
                    PointAdd(collider.gameObject.tag);
                    collider.gameObject.tag = "Food";
            }
        }
        CenterText.text = point.ToString();
    }

    void OnDrawGizmos()
    {
        if (!gizmosActive) return;
        Gizmos.color = Color.red;
        Gizmos.DrawSphere(this.transform.position, radius);
    }

    void PointAdd(string tagName)
    {
        switch (tagName)
        {
            case "Food_3":
                point += 3;
                break;
            case "Food_2":
                point += 2;
                break;
            case "Food_1":
                point += 1;
                break;
        }
    }
    
    /*void PointAdd()
    {
        Text[] text = GameObject.FindObjectsOfType<Text>();
        foreach (Text t in text)
        {
            if(t.gameObject.name == "PointText")
            {
                t.text = $"Ŀǰ����Ϊ{point}��";
                return;
            }
        }
        if (text == null)
        {
            Debug.Log("text��ȡΪ��");
        }
        else
        {
            Debug.Log("test��ȡ����");
        }
    }*/
}