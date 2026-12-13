using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class ChairStandTestPressButton : MonoBehaviour
{
    private GameObject ChairStandHint;
    private float waitTime = 10f;

    private void Awake()
    {
        ChairStandHint = GameObject.Find("ChairStandHint");
        ChairStandHint.SetActive(false);
    }

    public void OnButtonPress()
    {
        Debug.Log("ChairStandTestPressButton is Press");
        SPPBLevelManager.instance.testType = E_SPPBTestType.ChairStandTest;
        SPPBLevelManager.instance.ChangeOrSetTestType();
        ShowCanvas(waitTime);
    }
    
    private void ShowCanvas(float wait)
    {
        StartCoroutine(IE_ShowCanvas(wait));
    }

    IEnumerator IE_ShowCanvas(float wait)
    {
        ChairStandHint.SetActive(true);
        yield return new WaitForSeconds(wait);
        ChairStandHint.SetActive(false);
    }
}
