using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class SendAnimationToSFX : MonoBehaviour
{
    public PlayerPhontonSoundManager playerPhontonSoundManager;

    public void TriggerFootStepSFX()
    {
        playerPhontonSoundManager.PlayFootStep();
    }
}
