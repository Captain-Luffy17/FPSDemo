using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Photon.Pun;
using TMPro;
using UnityEngine.UI;


public class Health : MonoBehaviour
{
    public int health;
    public bool isLocalPlayer;

    public RectTransform healthBar;
    public float originalHealthBarWidth;

    [Header("UI")]
    public TextMeshProUGUI healthText;

    private void Start()
    {
        originalHealthBarWidth = healthBar.sizeDelta.x;
    }

    [PunRPC]
    public void TakeDamage(int _damage)
    {
        health -= _damage;
        
        healthBar.sizeDelta = new Vector2(originalHealthBarWidth * ((float)health / 100), healthBar.sizeDelta.y);

        healthText.text = health.ToString();
        if (health <= 0)
        {
            if (isLocalPlayer)
            {
                RoomManager.instance.spawnPlayer();
                
                RoomManager.instance.deaths++;
                RoomManager.instance.SetHashes();
            }

            Destroy(gameObject);
        }
    }
}
