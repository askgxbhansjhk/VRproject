using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class LoadScene_2 : MonoBehaviour
{
    private void Awake()
    {
        if (this.GetComponent<Button>() != null)
        {
            this.GetComponent<Button>().onClick.AddListener(OnButtonClick);
        }
    }

    public void OnButtonClick()
    {
        if(SceneManager.GetActiveScene().name != "Scene_2")
        SceneManager.LoadScene("Scene_2");
    }
}