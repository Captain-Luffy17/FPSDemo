using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Photon.Pun;
using TMPro;

public class PlayerSetUP : MonoBehaviour
{
    // Start is called before the first frame update
    public Movement movement;
    public GameObject Camera;

    public string nickName;

    public TextMeshPro nickNameText;

    public Transform TPWeaponHolder;

    public void isLocalPlayer()
    {
        TPWeaponHolder.gameObject.SetActive(false);

        movement.enabled = true;
        Camera.SetActive(true);
    }

    [PunRPC]
    public void setTPWeapon(int weaponIndex)
    {
        foreach (Transform child in TPWeaponHolder)
        {
            child.gameObject.SetActive(false);
        }
        TPWeaponHolder.GetChild(weaponIndex).gameObject.SetActive(true);
    }

    [PunRPC]
    public void setNickName(string _name)
    {
        nickName = _name;

        nickNameText.text = nickName;
    }
}
