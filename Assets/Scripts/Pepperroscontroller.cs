using UnityEngine;
using Unity.Robotics.ROSTCPConnector;
using RosMessageTypes.Geometry;

/// <summary>
/// 订阅 ROS2 的 /cmd_vel 话题，通过 ArticulationBody.TeleportRoot 移动 Pepper
/// 完美解决物理引擎拖拽导致的上半身脱节问题
/// 使用方法：挂载到 base_link 上
/// </summary>
public class PepperROSController : MonoBehaviour
{
    [Header("移动参数")]
    public float linearSpeedScale = 1.0f;
    public float angularSpeedScale = 1.0f;
    
    [Header("ROS 话题")]
    public string cmdVelTopic = "/cmd_vel";
    public bool showDebugLog = false;
    
    private ROSConnection ros;
    private ArticulationBody artBody;
    
    // 速度缓存
    private float linearX = 0f;
    private float linearY = 0f;
    private float angularZ = 0f;
    
    // 超时安全机制
    private float lastMessageTime = 0f;
    private float timeout = 0.5f;
    private int messageCount = 0;

    void Start()
    {
        ros = ROSConnection.GetOrCreateInstance();
        ros.Subscribe<TwistMsg>(cmdVelTopic, OnCmdVelReceived);
        
        // 获取当前物体上的 ArticulationBody
        artBody = GetComponent<ArticulationBody>();
        
        if (artBody == null) {
            Debug.LogError("[Pepper Controller] 未找到 ArticulationBody！请确认脚本挂载在 base_link 上");
        } else {
            Debug.Log($"[Pepper Controller] 已订阅 {cmdVelTopic}，使用 TeleportRoot 模式");
        }
    }

    void OnCmdVelReceived(TwistMsg msg)
    {
        linearX = (float)msg.linear.x;
        linearY = (float)msg.linear.y;
        angularZ = (float)msg.angular.z;
        lastMessageTime = Time.time;
        
        messageCount++;
        if (showDebugLog && messageCount % 60 == 1) {
            Debug.Log($"[Pepper Controller] 收到速度: X={linearX:F2}, Z={angularZ:F2}");
        }
    }

    void FixedUpdate()
    {
        if (artBody == null) return;
        
        // 如果超过 0.5 秒没有收到新指令，自动刹车
        if (Time.time - lastMessageTime > timeout)
        {
            linearX = 0; linearY = 0; angularZ = 0;
            return;
        }

        float dt = Time.fixedDeltaTime;
        
        Vector3 currentPos = artBody.transform.position;
        Quaternion currentRot = artBody.transform.rotation;
        
        // Unity 坐标系转换 (ROS Forward X -> Unity Z, ROS Left Y -> Unity -X)
        Vector3 forward = currentRot * Vector3.forward;
        Vector3 right = currentRot * Vector3.right;
        
        Vector3 movement = Vector3.zero;
        movement += forward * linearX * linearSpeedScale * dt;
        movement += (-right) * linearY * linearSpeedScale * dt;
        // 强制锁定 Y 轴，防止机器人飞起或钻地
        movement.y = 0; 
        
        Vector3 newPos = currentPos + movement;
        
        // 旋转 (ROS Z -> Unity -Y)
        float rotAngle = -angularZ * angularSpeedScale * Mathf.Rad2Deg * dt;
        Quaternion deltaRot = Quaternion.Euler(0, rotAngle, 0);
        Quaternion newRot = deltaRot * currentRot;
        
        // 核心修复点：使用运动学方式瞬间传送根节点
        artBody.TeleportRoot(newPos, newRot);
    }
}