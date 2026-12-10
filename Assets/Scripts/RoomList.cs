using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Photon.Pun;
using Photon.Realtime;

public class RoomList : MonoBehaviourPunCallbacks
{
    public static RoomList instance;

    public GameObject roomManagerGameObject;
    public RoomManager roomManager;

    [Header("UI")]
    public Transform roomListParent;
    public GameObject roomListItemPrefab;

    private List<RoomInfo> CachedroomList = new List<RoomInfo>();

   
    public void ChangeRoomToCreateName(string _name)
    {
        roomManager.roomNameToJoin = _name;
    }
   
   
   private void Awake()
    {
        instance = this;
    }
    
    IEnumerator Start()
    {
        if (PhotonNetwork.OfflineMode)
        {
            // 单机演示模式：跳过大厅，直接进本地房间
            roomManagerGameObject.SetActive(true);
            yield return null;

            PhotonNetwork.JoinOrCreateRoom("local-demo", null, null);
            yield return null;

            gameObject.SetActive(false);
            yield break;
        }

        if(PhotonNetwork.InRoom)
        {
            PhotonNetwork.LeaveRoom();
            PhotonNetwork.Disconnect();
        }

        yield return new WaitUntil(() => !PhotonNetwork.IsConnected);

        PhotonNetwork.ConnectUsingSettings();
    }

    override public void OnConnectedToMaster()
    {
        base.OnConnectedToMaster();
        PhotonNetwork.JoinLobby();
    }

    public override void OnRoomListUpdate(List<RoomInfo> roomList)
    {
        if(CachedroomList.Count <= 0)
        {
            CachedroomList = roomList;
        }
        else
        {
            foreach(var room in roomList)
            {
                for(int i=0; i<CachedroomList.Count; i++)
                {
                    if(CachedroomList[i].Name == room.Name)
                    {
                        List<RoomInfo> newList = CachedroomList;

                        if(room.RemovedFromList)
                        {
                            newList.RemoveAt(i);
                        }
                        else
                        {
                            newList[i] = room;
                        }


                        CachedroomList = newList;
                    }
                }
            }
        }

        UpdateUI();
    }


    void UpdateUI()
    {
        foreach(Transform roomItem in roomListParent)
        {
            Destroy(roomItem.gameObject);
        }

        foreach(var room in CachedroomList)
        {
            GameObject roomItem = Instantiate(roomListItemPrefab, roomListParent);

            roomItem.transform.GetChild(0).GetComponent<TMPro.TextMeshProUGUI>().text = room.Name;
            roomItem.transform.GetChild(1).GetComponent<TMPro.TextMeshProUGUI>().text = room.PlayerCount + "/" + room.MaxPlayers;
        
            roomItem.GetComponent<RoomItemButton>().roomName = room.Name;
        }
    }

    public void JoinRoomByName(string roomName)
    {
        roomManager.roomNameToJoin = roomName;
        roomManagerGameObject.SetActive(true);
    }
}
