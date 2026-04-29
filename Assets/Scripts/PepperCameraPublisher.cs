using UnityEngine;
using UnityEngine.Rendering;
using Unity.Robotics.ROSTCPConnector;
using Unity.Robotics.ROSTCPConnector.ROSGeometry;
using RosMessageTypes.Sensor;
using RosMessageTypes.Nav;
using RosMessageTypes.Std;
using RosMessageTypes.BuiltinInterfaces;
using RosMessageTypes.Geometry;
using RosMessageTypes.Tf2;
using System;

/// <summary>
/// 统一发布 RTAB-Map 所需的全部数据，使用 "直接相机位姿" 方案：
///   /odom 直接表达 odom → camera_rgb_optical_frame 的位姿
///   /tf 也发布 odom → camera_rgb_optical_frame
///   这样 RTAB-Map 的 frame_id = camera_rgb_optical_frame，
///   不需要查询任何 TF 链（base_link 被完全跳过）
///
/// 所有话题使用完全相同的时间戳。
/// </summary>
public class PepperCameraPublisher : MonoBehaviour
{
    [Header("相机参数")]
    public int imageWidth = 640;
    public int imageHeight = 480;
    public float fieldOfView = 57.2f;
    public float nearClip = 0.1f;
    public float farClip = 10.0f;

    [Header("相机位置偏移（相对于挂载点）")]
    public Vector3 cameraLocalPosition = new Vector3(0f, 0.04f, 0.06f);
    public Vector3 cameraLocalRotation = Vector3.zero;

    [Header("ROS 话题")]
    public string rgbImageTopic = "/camera/rgb/image_raw";
    public string depthImageTopic = "/camera/depth/image_raw";
    public string rgbCameraInfoTopic = "/camera/rgb/camera_info";
    public string depthCameraInfoTopic = "/camera/depth/camera_info";
    public string odomTopic = "/odom";
    public string cameraFrameId = "camera_rgb_optical_frame";

    [Header("发布频率")]
    public float publishRate = 10f;

    [Header("启动延迟")]
    public float startupDelay = 3.0f;

    [Header("深度渲染")]
    public Shader depthShader;

    // 内部组件
    private ROSConnection ros;
    private Camera rgbCamera;
    private Camera depthCamera;
    private RenderTexture rgbRT;
    private RenderTexture depthRT;
    private Texture2D rgbTex;
    private Texture2D depthTex;
    private float timer = 0f;
    private bool isReading = false;
    private int frameCount = 0;
    private float startTime;
    private bool isStarted = false;

    // CameraInfo
    private double fx, fy, cx, cy;

    // Odom 原点 = 相机的初始世界位置
    private Vector3 odomOrigin;

    void Start()
    {
        ros = ROSConnection.GetOrCreateInstance();
        ros.RegisterPublisher<ImageMsg>(rgbImageTopic);
        ros.RegisterPublisher<ImageMsg>(depthImageTopic);
        ros.RegisterPublisher<CameraInfoMsg>(rgbCameraInfoTopic);
        ros.RegisterPublisher<CameraInfoMsg>(depthCameraInfoTopic);
        ros.RegisterPublisher<OdometryMsg>(odomTopic);
        ros.RegisterPublisher<TFMessageMsg>("/tf");

        SetupCameras();
        CalculateCameraIntrinsics();

        startTime = Time.time;

        Debug.Log($"[PepperCam] 直接相机位姿模式 - 所有话题统一时间戳, " +
                  $"frame_id={cameraFrameId}, 频率={publishRate}Hz, 延迟={startupDelay}s");
    }

    void SetupCameras()
    {
        GameObject cameraHolder = new GameObject("CameraHolder");
        cameraHolder.transform.SetParent(transform, false);
        cameraHolder.transform.localPosition = cameraLocalPosition;
        cameraHolder.transform.localRotation = Quaternion.Euler(cameraLocalRotation);

        // RGB
        GameObject rgbObj = new GameObject("RGBCamera");
        rgbObj.transform.SetParent(cameraHolder.transform, false);
        rgbCamera = rgbObj.AddComponent<Camera>();
        rgbCamera.fieldOfView = fieldOfView;
        rgbCamera.nearClipPlane = nearClip;
        rgbCamera.farClipPlane = farClip;
        rgbCamera.enabled = false;

        rgbRT = new RenderTexture(imageWidth, imageHeight, 24, RenderTextureFormat.ARGB32);
        rgbRT.Create();
        rgbCamera.targetTexture = rgbRT;
        rgbTex = new Texture2D(imageWidth, imageHeight, TextureFormat.RGB24, false);

        // Depth
        GameObject depthObj = new GameObject("DepthCamera");
        depthObj.transform.SetParent(cameraHolder.transform, false);
        depthCamera = depthObj.AddComponent<Camera>();
        depthCamera.fieldOfView = fieldOfView;
        depthCamera.nearClipPlane = nearClip;
        depthCamera.farClipPlane = farClip;
        depthCamera.enabled = false;
        depthCamera.clearFlags = CameraClearFlags.SolidColor;
        depthCamera.backgroundColor = Color.black;

        depthRT = new RenderTexture(imageWidth, imageHeight, 24, RenderTextureFormat.RFloat);
        depthRT.Create();
        depthCamera.targetTexture = depthRT;
        depthTex = new Texture2D(imageWidth, imageHeight, TextureFormat.RFloat, false);

        if (depthShader == null)
            depthShader = Shader.Find("Custom/DepthToLinear");

        if (depthShader != null)
            Debug.Log("[PepperCam] 深度 Shader 加载成功");
        else
            Debug.LogWarning("[PepperCam] 未找到 Custom/DepthToLinear Shader");
    }

    void CalculateCameraIntrinsics()
    {
        float fovRad = fieldOfView * Mathf.Deg2Rad;
        fy = imageHeight / (2.0 * Math.Tan(fovRad / 2.0));
        fx = fy;
        cx = imageWidth / 2.0;
        cy = imageHeight / 2.0;
        Debug.Log($"[PepperCam] 内参: fx={fx:F1}, fy={fy:F1}, cx={cx:F1}, cy={cy:F1}");
    }

    void Update()
    {
        if (!isStarted)
        {
            if (Time.time - startTime >= startupDelay)
            {
                isStarted = true;
                // 延迟结束后，记录相机的稳定初始世界位置作为 odom 原点
                odomOrigin = rgbCamera.transform.position;
                Debug.Log($"[PepperCam] 延迟结束，odom 原点(相机世界位置): {odomOrigin}");
            }
            return;
        }

        timer += Time.deltaTime;
        if (timer >= 1f / publishRate && !isReading)
        {
            timer = 0f;
            CaptureAndPublish();
        }
    }

    void CaptureAndPublish()
    {
        isReading = true;

        // ========== 唯一时间戳 ==========
        long ticks = System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        int secs = (int)(ticks / 1000);
        uint nsecs = (uint)((ticks % 1000) * 1000000);
        TimeMsg timeNow = new TimeMsg { sec = secs, nanosec = nsecs };

        // ========== 相机在 odom 坐标系中的位姿（直接计算，不经过 base_link） ==========
        Transform camT = rgbCamera.transform;

        // 位置：相机世界位置 - odom 原点 → FLU
        Vector3 camDisplacement = camT.position - odomOrigin;
        Vector3 camPosFLU = UnityToFLU(camDisplacement);

        // 旋转：光学坐标系各轴在世界 FLU 中的方向
        //   optical X = camera right
        //   optical Y = camera -up (向下)
        //   optical Z = camera forward (视线方向)
        Vector3 optX_flu = UnityToFLU(camT.right);
        Vector3 optY_flu = UnityToFLU(-camT.up);
        Vector3 optZ_flu = UnityToFLU(camT.forward);

        float camQx, camQy, camQz, camQw;
        RotationMatrixToQuaternion(
            optX_flu.x, optY_flu.x, optZ_flu.x,
            optX_flu.y, optY_flu.y, optZ_flu.y,
            optX_flu.z, optY_flu.z, optZ_flu.z,
            out camQx, out camQy, out camQz, out camQw);

        // ========== /odom: odom → camera_rgb_optical_frame ==========
        OdometryMsg odomMsg = new OdometryMsg
        {
            header = new HeaderMsg { stamp = timeNow, frame_id = "odom" },
            child_frame_id = cameraFrameId,
            pose = new PoseWithCovarianceMsg
            {
                pose = new PoseMsg
                {
                    position = new PointMsg(camPosFLU.x, camPosFLU.y, camPosFLU.z),
                    orientation = new QuaternionMsg(camQx, camQy, camQz, camQw)
                }
            },
            twist = new TwistWithCovarianceMsg
            {
                twist = new TwistMsg
                {
                    linear = new Vector3Msg(0, 0, 0),
                    angular = new Vector3Msg(0, 0, 0)
                }
            }
        };

        // ========== TF: odom → camera_rgb_optical_frame ==========
        TFMessageMsg tfMsg = new TFMessageMsg
        {
            transforms = new TransformStampedMsg[]
            {
                new TransformStampedMsg
                {
                    header = new HeaderMsg { stamp = timeNow, frame_id = "odom" },
                    child_frame_id = cameraFrameId,
                    transform = new TransformMsg
                    {
                        translation = new Vector3Msg(camPosFLU.x, camPosFLU.y, camPosFLU.z),
                        rotation = new QuaternionMsg(camQx, camQy, camQz, camQw)
                    }
                }
            }
        };

        // ========== 渲染 RGB ==========
        rgbCamera.Render();
        RenderTexture.active = rgbRT;
        rgbTex.ReadPixels(new Rect(0, 0, imageWidth, imageHeight), 0, 0);
        rgbTex.Apply();
        RenderTexture.active = null;

        byte[] rgbData = FlipImageVertically(rgbTex.GetRawTextureData(), imageWidth, imageHeight, 3);

        ImageMsg rgbMsg = new ImageMsg
        {
            header = new HeaderMsg { stamp = timeNow, frame_id = cameraFrameId },
            height = (uint)imageHeight,
            width = (uint)imageWidth,
            encoding = "rgb8",
            is_bigendian = 0,
            step = (uint)(imageWidth * 3),
            data = rgbData
        };

        // ========== 渲染深度 ==========
        if (depthShader != null)
        {
            depthCamera.RenderWithShader(depthShader, "");
            RenderTexture.active = depthRT;
            depthTex.ReadPixels(new Rect(0, 0, imageWidth, imageHeight), 0, 0);
            depthTex.Apply();
            RenderTexture.active = null;
        }

        byte[] depthData = ConvertDepthToUint16mm(depthTex, imageWidth, imageHeight);

        ImageMsg depthMsg = new ImageMsg
        {
            header = new HeaderMsg { stamp = timeNow, frame_id = cameraFrameId },
            height = (uint)imageHeight,
            width = (uint)imageWidth,
            encoding = "16UC1",
            is_bigendian = 0,
            step = (uint)(imageWidth * 2),
            data = depthData
        };

        // ========== CameraInfo ==========
        CameraInfoMsg cameraInfo = BuildCameraInfo(timeNow);

        // ========== 调试 ==========
        frameCount++;
        if (frameCount % 50 == 1)
        {
            Color[] pixels = depthTex.GetPixels();
            int centerIdx = (imageHeight / 2) * imageWidth + (imageWidth / 2);
            float centerDepth = pixels[centerIdx].r;

            Debug.Log($"[PepperCam] #{frameCount} " +
                      $"camPos=({camPosFLU.x:F3},{camPosFLU.y:F3},{camPosFLU.z:F3}) " +
                      $"camQ=({camQx:F3},{camQy:F3},{camQz:F3},{camQw:F3}) " +
                      $"depth={centerDepth:F3}m stamp={secs}.{nsecs}");
        }

        // ========== 发布全部（同一时间戳） ==========
        ros.Publish(odomTopic, odomMsg);
        ros.Publish("/tf", tfMsg);
        ros.Publish(rgbImageTopic, rgbMsg);
        ros.Publish(depthImageTopic, depthMsg);
        ros.Publish(rgbCameraInfoTopic, cameraInfo);
        ros.Publish(depthCameraInfoTopic, cameraInfo);

        isReading = false;
    }

    // ==================== 工具方法 ====================

    Vector3 UnityToFLU(Vector3 v)
    {
        return new Vector3(v.z, -v.x, v.y);
    }

    void RotationMatrixToQuaternion(
        float m00, float m01, float m02,
        float m10, float m11, float m12,
        float m20, float m21, float m22,
        out float qx, out float qy, out float qz, out float qw)
    {
        float trace = m00 + m11 + m22;

        if (trace > 0)
        {
            float s = Mathf.Sqrt(trace + 1.0f) * 2f;
            qw = 0.25f * s;
            qx = (m21 - m12) / s;
            qy = (m02 - m20) / s;
            qz = (m10 - m01) / s;
        }
        else if (m00 > m11 && m00 > m22)
        {
            float s = Mathf.Sqrt(1.0f + m00 - m11 - m22) * 2f;
            qw = (m21 - m12) / s;
            qx = 0.25f * s;
            qy = (m01 + m10) / s;
            qz = (m02 + m20) / s;
        }
        else if (m11 > m22)
        {
            float s = Mathf.Sqrt(1.0f + m11 - m00 - m22) * 2f;
            qw = (m02 - m20) / s;
            qx = (m01 + m10) / s;
            qy = 0.25f * s;
            qz = (m12 + m21) / s;
        }
        else
        {
            float s = Mathf.Sqrt(1.0f + m22 - m00 - m11) * 2f;
            qw = (m10 - m01) / s;
            qx = (m02 + m20) / s;
            qy = (m12 + m21) / s;
            qz = 0.25f * s;
        }
    }

    byte[] FlipImageVertically(byte[] data, int width, int height, int channels)
    {
        byte[] flipped = new byte[data.Length];
        int rowSize = width * channels;
        for (int y = 0; y < height; y++)
        {
            int srcRow = (height - 1 - y) * rowSize;
            int dstRow = y * rowSize;
            Buffer.BlockCopy(data, srcRow, flipped, dstRow, rowSize);
        }
        return flipped;
    }

    byte[] ConvertDepthToUint16mm(Texture2D depthTexture, int width, int height)
    {
        byte[] result = new byte[width * height * 2];
        Color[] pixels = depthTexture.GetPixels();

        for (int y = 0; y < height; y++)
        {
            int srcY = height - 1 - y;
            for (int x = 0; x < width; x++)
            {
                float depthMeters = pixels[srcY * width + x].r;
                ushort depthMm = 0;
                if (depthMeters > 0 && depthMeters < farClip)
                {
                    depthMm = (ushort)Mathf.Clamp(depthMeters * 1000f, 0, 65535);
                }
                int idx = (y * width + x) * 2;
                result[idx] = (byte)(depthMm & 0xFF);
                result[idx + 1] = (byte)((depthMm >> 8) & 0xFF);
            }
        }
        return result;
    }

    CameraInfoMsg BuildCameraInfo(TimeMsg stamp)
    {
        CameraInfoMsg info = new CameraInfoMsg();
        info.header = new HeaderMsg { stamp = stamp, frame_id = cameraFrameId };
        info.height = (uint)imageHeight;
        info.width = (uint)imageWidth;
        info.distortion_model = "plumb_bob";
        info.d = new double[] { 0, 0, 0, 0, 0 };
        info.k = new double[] { fx, 0, cx, 0, fy, cy, 0, 0, 1 };
        info.r = new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 };
        info.p = new double[] { fx, 0, cx, 0, 0, fy, cy, 0, 0, 0, 1, 0 };
        info.binning_x = 0;
        info.binning_y = 0;
        return info;
    }

    void OnDestroy()
    {
        if (rgbRT != null) { rgbRT.Release(); Destroy(rgbRT); }
        if (depthRT != null) { depthRT.Release(); Destroy(depthRT); }
        if (rgbTex != null) Destroy(rgbTex);
        if (depthTex != null) Destroy(depthTex);
    }
}
