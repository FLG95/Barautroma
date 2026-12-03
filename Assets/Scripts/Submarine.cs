using System;
using UnityEngine;

public class Submarine : MonoBehaviour
{

    private bool shouldMove;
    
    
    public void FixedUpdate()
    {
        if (shouldMove)
        {
            transform.position += new Vector3(-1f, 0f, 0f);

            shouldMove = false;
        }
    }

    public void Move()
    {
        shouldMove = false;
    }
}
