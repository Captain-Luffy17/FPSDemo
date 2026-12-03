using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Photon.Pun;

public class PlayerPhontonSoundManager : MonoBehaviour
{
    public AudioSource footStepSource;
    public AudioClip footStepSFX;

    public AudioSource gunShotSource;
    public AudioClip[] gunShotSFX;

    public void PlayFootStep()
    {
        GetComponent<PhotonView>().RPC("PlayFootStepRPC", RpcTarget.All);
    }

    [PunRPC]
    public void PlayFootStepRPC()
    {
        footStepSource.clip = footStepSFX;

        footStepSource.pitch = Random.Range(0.7f, 1.2f);
        footStepSource.volume = Random.Range(0.2f, 0.35f);

        footStepSource.Play();
    }

    public void PlayGunShot(int _index)
    {
        GetComponent<PhotonView>().RPC("PlayGunShotRPC", RpcTarget.All, _index);
    }
    [PunRPC]
    public void PlayGunShotRPC(int _index)
    {
        gunShotSource.clip = gunShotSFX[_index];

        gunShotSource.pitch = Random.Range(0.7f, 1.2f);
        gunShotSource.volume = Random.Range(0.2f, 0.35f);

        gunShotSource.Play();
    }
}
