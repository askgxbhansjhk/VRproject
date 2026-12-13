using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class BalanceTestPressButton : MonoBehaviour
{
    private GameObject BalanceHint;
    private float waitTime = 10f;

    private void Awake()
    {
        BalanceHint = GameObject.Find("BalanceHint");
        BalanceHint.SetActive(false);
    }

    public void OnButtonPress()
    {
        Debug.Log("ChairStandTestPressButton is Press");
        SPPBLevelManager.instance.testType = E_SPPBTestType.BalanceTest;
        SPPBLevelManager.instance.ChangeOrSetTestType();
        ShowCanvas(waitTime);
    }
    
    private void ShowCanvas(float wait)
    {
        StartCoroutine(IE_ShowCanvas(wait));
    }

    IEnumerator IE_ShowCanvas(float wait)
    {
        BalanceHint.SetActive(true);
        yield return new WaitForSeconds(wait);
        BalanceHint.SetActive(false);
    }
}