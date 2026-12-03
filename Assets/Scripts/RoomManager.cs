using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Photon.Pun;
using HashTable = ExitGames.Client.Photon.Hashtable;

public class RoomManager : MonoBehaviourPunCallbacks
{
    public static RoomManager instance;
    public GameObject player;
    public Transform[] spawnPoints;
    [Space]
    public GameObject roomCam;

    [Space]
    public GameObject GameUI;
    public GameObject ConnectingUI;

    private string nickName = "unnamed";

    [HideInInspector]
    public int kills = 0;
    [HideInInspector]
    public int deaths = 0;


    public string roomNameToJoin = "test";

    public void ChangeNickName(string _name)
    {
        nickName = _name;
    }

    public void JoinRoomButtonPressed()
    {
        Debug.Log("Connecting...");
        if (!PhotonNetwork.IsConnectedAndReady ||
    PhotonNetwork.Server != Photon.Realtime.ServerConnection.MasterServer ||
    PhotonNetwork.InRoom)
        {
            return;
        }
        PhotonNetwork.JoinOrCreateRoom(roomNameToJoin, null, null);

        GameUI.SetActive(false);
        ConnectingUI.SetActive(true);

    }

    void Awake()
    {
        instance = this;
    }
    // Start is called before the first frame update

    override public void OnJoinedRoom()
    {
        base.OnJoinedRoom();
        Debug.Log("We are in the room");

        roomCam.SetActive(false);

        spawnPlayer();
    }


    public void spawnPlayer()
    {
        Transform spawnPoint = spawnPoints[Random.Range(0, spawnPoints.Length)];

        GameObject _player = PhotonNetwork.Instantiate(player.name, spawnPoint.position, spawnPoint.rotation);
        _player.GetComponent<PlayerSetUP>().isLocalPlayer();
        _player.GetComponent<Health>().isLocalPlayer = true;

        _player.GetComponent<PhotonView>().RPC("setNickName", RpcTarget.AllBuffered, nickName);

        PhotonNetwork.LocalPlayer.NickName = nickName;
    }

    public void SetHashes()
    {
        try
        {
            HashTable hash = PhotonNetwork.LocalPlayer.CustomProperties;
            hash["kills"] = kills;
            hash["deaths"] = deaths;

            PhotonNetwork.LocalPlayer.SetCustomProperties(hash);
        }
        catch
        {
        }
    }
}
