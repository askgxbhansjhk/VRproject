using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class GaitSpeedTestPressButton : MonoBehaviour
{
    private GameObject GaitSpeedHint;
    private float waitTime = 10f;

    private void Awake()
    {
        GaitSpeedHint = GameObject.Find("GaitSpeedHint");
        GaitSpeedHint.SetActive(false);
    }

    public void OnButtonPress()
    {
        Debug.Log("GaitSpeedTestPressButton is Press");
        SPPBLevelManager.instance.testType = E_SPPBTestType.GaitSpeedTest;
        SPPBLevelManager.instance.ChangeOrSetTestType();
        ShowCanvas(waitTime);
    }
    
    private void ShowCanvas(float wait)
    {
        StartCoroutine(IE_ShowCanvas(wait));
    }

    IEnumerator IE_ShowCanvas(float wait)
    {
        GaitSpeedHint.SetActive(true);
        yield return new WaitForSeconds(wait);
        GaitSpeedHint.SetActive(false);
    }
    
}