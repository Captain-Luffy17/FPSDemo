using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Photon.Pun;
using TMPro;
using Photon.Pun.UtilityScripts;

public class Weapon : MonoBehaviour
{
    public int damage;
    public Camera camera1;
    public float fireRate;
    private float nextFire;

    [Header("VFX")]
    public GameObject hitVFX;

    [Header("Ammo")]
    public int mag = 5;
    public int magAmmo = 30;
    public int ammo = 30;

    [Header("UI")]
    public TextMeshProUGUI ammoText;
    public TextMeshProUGUI magText;

    [Header("Animation")]
    public Animation anim;
    public AnimationClip reload;

    [Header("Recoil Settings")]
    // [Range(0, 1)]
    // public float recoilpercent = 0.3f;
    [Range(0, 2)]
    public float recoverpercent = 0.7f;
    [Space]
    public float recoilUp = 1f;
    public float recoilBack = 0f;

    [Header("SFX")]
    public int shotSFXIndex = 0;
    public PlayerPhontonSoundManager playerPhontonSoundManager;

    private Vector3 originalPosition;
    private Vector3 recoilVelocity = Vector3.zero;
    private bool recoiling;
    private bool recovering;
    private float recoilLength;
    private float recoverLength;
    void Start()
    {
        ammoText.text = ammo + "/" + magAmmo;
        magText.text = mag.ToString();
        originalPosition = transform.localPosition;
        recoilLength = 0;
        recoverLength = 1 / fireRate * recoverpercent;
    }
    void Update()
    {
        if (nextFire > 0)
        {
            nextFire -= Time.deltaTime;
        }

        if (Input.GetButton("Fire1") && nextFire <= 0 && ammo > 0 && anim.isPlaying == false)
        {
            nextFire = 1 / fireRate;
            ammo--;
            ammoText.text = ammo + "/" + magAmmo;
            magText.text = mag.ToString();
            Fire();
        }
        if (ammo <= 0 && mag > 0 && anim.isPlaying == false)
        {
            Reload();
        }
        if (Input.GetKeyDown(KeyCode.R) && mag > 0 && anim.isPlaying == false && ammo < magAmmo)
        {
            Reload();
        }

        if (recoiling)
        {
            Recoil();
        }
        if (recovering)
        {
            Recovering();
        }
    }

    public void Reload()
    {
        anim.Play(reload.name);
        if (mag > 0)
        {
            mag--;
            ammo = magAmmo;
        }
        magText.text = mag.ToString();
        ammoText.text = ammo + "/" + magAmmo;
    }

    void Fire()
    {
        recoiling = true;
        recovering = false;
        playerPhontonSoundManager.gunShotSource.clip = playerPhontonSoundManager.gunShotSFX[shotSFXIndex];
        playerPhontonSoundManager.gunShotSource.pitch = Random.Range(0.7f, 1.2f);
        playerPhontonSoundManager.gunShotSource.volume = Random.Range(0.2f, 0.35f);
        playerPhontonSoundManager.gunShotSource.Play();
        //Raycast

        Ray ray = new Ray(camera1.transform.position, camera1.transform.forward);
        RaycastHit hit;
        if (Physics.Raycast(ray.origin, ray.direction, out hit, 100f))
        {
            PhotonNetwork.Instantiate(hitVFX.name, hit.point, Quaternion.identity);

            var enemy = hit.collider.GetComponentInParent<AIEnemyController>();
            if (enemy != null && !enemy.IsDead)
            {
                if (damage >= enemy.Health)
                {
                    RoomManager.instance.kills++;
                    RoomManager.instance.SetHashes();
                    PhotonNetwork.LocalPlayer.AddScore(20);
                }

                enemy.photonView.RPC("TakeDamage", RpcTarget.All, damage);
                return;
            }

            if (hit.transform.gameObject.GetComponent<Health>())
            {
                if (damage >= hit.transform.gameObject.GetComponent<Health>().health)
                {
                    RoomManager.instance.kills++;
                    RoomManager.instance.SetHashes();
                    PhotonNetwork.LocalPlayer.AddScore(20);
                }
                hit.transform.gameObject.GetComponent<PhotonView>().RPC("TakeDamage", RpcTarget.All, damage);
            }
        }
    }

    void Recoil()
    {
        Vector3 finalPosition = new Vector3(originalPosition.x, originalPosition.y + recoilUp, originalPosition.z - recoilBack);

        transform.localPosition = Vector3.SmoothDamp(transform.localPosition, finalPosition, ref recoilVelocity, recoilLength);
        if (transform.localPosition == finalPosition)
        {
            recoiling = false;
            recovering = true;
        }
    }

    void Recovering()
    {
        transform.localPosition = Vector3.SmoothDamp(transform.localPosition, originalPosition, ref recoilVelocity, recoverLength);
        if (transform.localPosition == originalPosition)
        {
            recoiling = false;
            recovering = false;
        }
    }
}
