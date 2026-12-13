using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.PlayerLoop;

public class NonePressButton : MonoBehaviour
{
    private GameObject NoneHint;

    private void Awake()
    {
        NoneHint = GameObject.Find("NoneHint");
    }

    private void Update()
    {
        if (SPPBLevelManager.instance.testType == E_SPPBTestType.None)
        {
            NoneHint.SetActive(true);
        }
        else
        {
            NoneHint.SetActive(false);
        }
    }


}