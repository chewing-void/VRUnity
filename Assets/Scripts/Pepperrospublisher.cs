using UnityEngine;
using Unity.Robotics.ROSTCPConnector;
using Unity.Robotics.ROSTCPConnector.ROSGeometry;
using RosMessageTypes.Sensor;
using RosMessageTypes.Std;
using RosMessageTypes.BuiltinInterfaces;
using System.Collections.Generic;

/// <summary>
/// 仅发布 Pepper 的关节状态 (/joint_states)
/// /odom 和 /tf 已移至 PepperCameraPublisher 统一发布，确保时间戳一致
/// </summary>
public class PepperROSPublisher : MonoBehaviour
{
    [Header("ROS 话题")]
    public string jointStatesTopic = "/joint_states";

    [Header("发布频率")]
    public float publishRate = 20f; // Hz

    private ROSConnection ros;
    private float timer = 0f;

    // 关节名称列表
    private string[] jointNames = new string[] {
        "HeadYaw", "HeadPitch",
        "LShoulderPitch", "LShoulderRoll", "LElbowYaw", "LElbowRoll",
        "LWristYaw", "LHand",
        "RShoulderPitch", "RShoulderRoll", "RElbowYaw", "RElbowRoll",
        "RWristYaw", "RHand",
        "HipRoll", "HipPitch", "KneePitch"
    };

    private Dictionary<string, ArticulationBody> jointBodies = new Dictionary<string, ArticulationBody>();

    void Start()
    {
        ros = ROSConnection.GetOrCreateInstance();
        ros.RegisterPublisher<JointStateMsg>(jointStatesTopic);

        FindJoints(transform);
        Debug.Log($"[PepperJoints] 关节状态发布器启动，找到 {jointBodies.Count} 个关节");
    }

    void FindJoints(Transform parent)
    {
        foreach (Transform child in parent)
        {
            ArticulationBody ab = child.GetComponent<ArticulationBody>();
            if (ab != null && ab.jointType != ArticulationJointType.FixedJoint)
            {
                if (!jointBodies.ContainsKey(child.name))
                    jointBodies[child.name] = ab;
            }
            FindJoints(child);
        }
    }

    void Update()
    {
        timer += Time.deltaTime;
        if (timer >= 1f / publishRate)
        {
            PublishJointStates();
            timer = 0f;
        }
    }

    void PublishJointStates()
    {
        long ticks = System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        int secs = (int)(ticks / 1000);
        uint nsecs = (uint)((ticks % 1000) * 1000000);
        TimeMsg timeNow = new TimeMsg { sec = secs, nanosec = nsecs };

        List<string> names = new List<string>();
        List<double> positions = new List<double>();
        foreach (string jointName in jointNames)
        {
            if (jointBodies.ContainsKey(jointName))
            {
                names.Add(jointName);
                positions.Add(jointBodies[jointName].jointPosition[0]);
            }
        }

        JointStateMsg jointState = new JointStateMsg
        {
            header = new HeaderMsg { stamp = timeNow, frame_id = "" },
            name = names.ToArray(),
            position = positions.ToArray(),
            velocity = new double[names.Count],
            effort = new double[names.Count]
        };

        ros.Publish(jointStatesTopic, jointState);
    }
}
