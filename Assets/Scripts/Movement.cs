using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Movement : MonoBehaviour
{

    public float walkSpeed = 4f;
    public float maxVelocityChange = 10f;

    public float knivewalkSpeed = 8f;
    public float knivesprintSpeed = 18f;


    public float sprintSpeed = 14f;
    public float jumpHeight = 14.0f;

    public float airControl = 0.5f;
    private bool sprinting;
    private bool jumping;
    public bool grounded = false;

    public Vector2 input;
    public Rigidbody rb;

    [Header("Animation")]
    public Animation handAnimation;
    public AnimationClip handWalkAnimation;
    public AnimationClip handIdleAnimation;

    // Start is called before the first frame update
    void Start()
    {
        rb = GetComponent<Rigidbody>();
    }

    // Update is called once per frame
    void Update()
    {
        input = new Vector2(Input.GetAxis("Horizontal"), Input.GetAxis("Vertical"));
        input.Normalize();
        sprinting = Input.GetButton("Sprint");
        jumping = Input.GetButton("Jump");
    }



    private void OnTriggerStay(Collider other)
    {
        grounded = true;
    }
    void FixedUpdate()
    {
        if (grounded)
        {
            if (jumping)
            {
                rb.velocity = new Vector3(rb.velocity.x, jumpHeight, rb.velocity.z);
            }
            else if (input.magnitude > 0.5f)
            {
                if (!Input.GetButton("Fire1"))
                {
                    handAnimation.clip = handWalkAnimation;
                    handAnimation.Play();
                }
                else
                {
                    handAnimation.Stop(handWalkAnimation.name);
                    handAnimation.clip = handIdleAnimation;
                    handAnimation.Play();
                }
                rb.AddForce(CalculateVelocity(sprinting ? sprintSpeed : walkSpeed), ForceMode.VelocityChange);
            }
            else
            {
                handAnimation.clip = handIdleAnimation;
                handAnimation.Play();
                var velocity1 = rb.velocity;
                velocity1 = new Vector3(velocity1.x * 0.2f * Time.fixedDeltaTime, velocity1.y, velocity1.z * 0.2f * Time.fixedDeltaTime);
                rb.velocity = velocity1;
            }
        }
        else
        {
            if (input.magnitude > 0.5f)
            {
                if (WeaponSwitcher.selectedWeapon == 2)
                {
                    rb.AddForce(CalculateVelocity(sprinting ? knivesprintSpeed * airControl : knivewalkSpeed * airControl), ForceMode.VelocityChange);
                }
                else
                {
                    rb.AddForce(CalculateVelocity(sprinting ? knivesprintSpeed * airControl : knivewalkSpeed * airControl), ForceMode.VelocityChange);
                }
                rb.AddForce(CalculateVelocity(sprinting ? sprintSpeed * airControl : walkSpeed * airControl), ForceMode.VelocityChange);
            }
            else
            {
                var velocity1 = rb.velocity;
                velocity1 = new Vector3(velocity1.x * 0.2f * Time.fixedDeltaTime, velocity1.y, velocity1.z * 0.2f * Time.fixedDeltaTime);
                rb.velocity = velocity1;
            }
        }
        grounded = false;
    }
    Vector3 CalculateVelocity(float _speed)
    {
        Vector3 targetVelocity = new Vector3(input.x, 0, input.y);
        targetVelocity = transform.TransformDirection(targetVelocity);
        targetVelocity *= _speed; //targetVelocity *= walkSpeed;                        

        Vector3 velocity = rb.velocity;
        Vector3 velocityChange = (targetVelocity - velocity);
        if (input.magnitude > 0.5f)
        {
            velocityChange.x = Mathf.Clamp(velocityChange.x, -maxVelocityChange, maxVelocityChange);
            velocityChange.z = Mathf.Clamp(velocityChange.z, -maxVelocityChange, maxVelocityChange);
            velocityChange.y = 0;
        }
        else
        {
            return Vector3.zero;
        }
        return velocityChange;
    }
}
