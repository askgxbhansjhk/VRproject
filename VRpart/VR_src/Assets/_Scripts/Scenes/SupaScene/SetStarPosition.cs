using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class SetStarPosition : MonoBehaviour
{
    // Start is called before the first frame update
    void Start()
    {
        GameObject.Find("PlayerWithButtonB").transform.position = transform.position;
        GameObject.Find("VRCamera").transform.position = transform.position;
    }

    
}
