using UnityEngine;

/// <summary>Keeps a crew member (driver or conductor) in their pose: the driver seated with hands on the wheel, the conductor standing.</summary>
public class CrewPose : MonoBehaviour
{
    public bool sitting;
    HumanAnimator anim;

    void Start() { anim = GetComponent<HumanAnimator>(); }

    void Update() { if (anim != null) anim.Set(0f, sitting, false); }
}
