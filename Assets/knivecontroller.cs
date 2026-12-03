using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class knivecontroller : MonoBehaviour
{
    [Header("Animation")]
    public Animation animationComponent;
    public AnimationClip leftAnimation;
    public AnimationClip rightAnimation;

    [Header("Settings")]
    public float cooldown = 0.15f;

    private float nextActionTime;

    private void Awake()
    {
        if (animationComponent == null)
        {
            animationComponent = GetComponentInChildren<Animation>();
        }
    }

    void Update()
    {
        if (Time.time < nextActionTime)
        {
            return;
        }

        if (Input.GetMouseButtonDown(0))
        {
            PlayAttack(leftAnimation);
        }
        else if (Input.GetMouseButtonDown(1))
        {
            PlayAttack(rightAnimation);
        }
    }

    private void PlayAttack(AnimationClip animationClip)
    {
        if (animationComponent == null || animationClip == null)
        {
            return;
        }

        nextActionTime = Time.time + Mathf.Max(cooldown, 0.01f);

        if (animationComponent.GetClip(animationClip.name) == null)
        {
            animationComponent.AddClip(animationClip, animationClip.name);
        }

        animationComponent.Stop();
        animationComponent.Play(animationClip.name);
    }

    private void OnDisable()
    {
        if (animationComponent != null)
        {
            animationComponent.Stop();
        }
    }
}
