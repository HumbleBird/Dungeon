using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 휴식 자세 (직업별): 앉는 클립이 없어서 뼈 방향으로 직접 만든 자세다. 어떤 휴머노이드 모델에도 같은 모양이 나온다.
    /// 방향은 유닛 기준 (x = 오른쪽, y = 위, z = 앞). 기울기는 x가 +면 앞으로 숙임.
    /// </summary>
    public class RestPose
    {
        public float HipPitch, ChestPitch, HeadPitch;
        public Vector3 ThighL, ShinL, ThighR, ShinR, ArmL, ForeL, ArmR, ForeR;
        public bool FlatL, FlatR;      // 발바닥을 바닥에 붙인다 (아니면 정강이를 따라감)
        public Vector3 WeaponR, WeaponL;   // 손에 든 무기의 끝이 향하는 쪽 (0 = 그대로)

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        /// <summary>검: 왼 무릎만 세워 끌어안고, 칼은 품에 안아 어깨에 기댄다. 접은 오른발로 바로 박차고 나갈 수 있다.</summary>
        public static readonly RestPose Blade = new RestPose
        {
            HipPitch = -4, ChestPitch = 16, HeadPitch = 6,
            ThighL = V(-0.12f, 0.7f, 0.7f), ShinL = V(0, -1f, 0.12f), FlatL = true,
            ThighR = V(0.75f, -0.1f, 0.65f), ShinR = V(-0.95f, -0.1f, 0.05f),
            ArmL = V(-0.35f, -0.5f, 0.75f), ForeL = V(0.95f, -0.25f, 0.25f),
            ArmR = V(0.3f, -0.92f, 0.2f), ForeR = V(-0.7f, 0.1f, 0.65f),
            WeaponR = V(0.3f, 0.93f, -0.2f),
        };

        /// <summary>활: 한 다리는 뻗고 뒤로 기대앉아, 세운 무릎에 활 든 팔을 걸친다.</summary>
        public static readonly RestPose Bow = new RestPose
        {
            HipPitch = -14, ChestPitch = -10, HeadPitch = 4,
            ThighL = V(-0.2f, 0.6f, 0.78f), ShinL = V(0, -1f, 0.1f), FlatL = true,
            ThighR = V(0.3f, 0.02f, 1f), ShinR = V(0.12f, -0.12f, 1f),
            ArmL = V(-0.2f, -0.35f, 0.9f), ForeL = V(0.1f, -0.1f, 1f),
            ArmR = V(0.4f, -0.85f, -0.4f), ForeR = V(0.1f, -1f, -0.15f),
            WeaponL = V(0.2f, 0.95f, 0.2f), WeaponR = V(1f, 0.05f, 0.3f),
        };

        /// <summary>지팡이: 책상다리로 앉아 지팡이를 무릎에 가로로 얹고 명상한다.</summary>
        public static readonly RestPose Staff = new RestPose
        {
            HipPitch = 0, ChestPitch = 6, HeadPitch = 14,
            ThighL = V(-0.85f, -0.02f, 0.55f), ShinL = V(0.9f, -0.18f, 0.3f),
            ThighR = V(0.85f, 0f, 0.55f), ShinR = V(-0.9f, -0.12f, 0.12f),
            ArmL = V(-0.25f, -0.85f, 0.45f), ForeL = V(0.1f, -0.25f, 0.95f),
            ArmR = V(0.25f, -0.85f, 0.45f), ForeR = V(-0.1f, -0.25f, 0.95f),
            WeaponR = V(-1f, 0.04f, 0f), WeaponL = V(1f, 0.04f, 0f),
        };

        /// <summary>기도: 두 무릎을 꿇고 세운 지팡이를 두 손으로 잡은 채 고개를 숙인다.</summary>
        public static readonly RestPose Pray = new RestPose
        {
            HipPitch = 2, ChestPitch = 14, HeadPitch = 30,
            ThighL = V(-0.2f, -0.12f, 0.97f), ShinL = V(0.05f, -0.1f, -1f),
            ThighR = V(0.2f, -0.12f, 0.97f), ShinR = V(-0.05f, -0.1f, -1f),
            ArmL = V(0.1f, -0.65f, 0.75f), ForeL = V(0.45f, 0.35f, 0.8f),
            ArmR = V(-0.1f, -0.65f, 0.75f), ForeR = V(-0.45f, 0.35f, 0.8f),
            WeaponR = V(0, -1f, 0.04f),   // 머리 장식 쪽을 짧게 쥐는 지팡이라 긴 쪽(자루)이 아래로
        };

        /// <summary>단검: 앉지 않고 쪼그려 한 손은 바닥을 짚고, 단검은 가슴 앞에 감춘다.</summary>
        public static readonly RestPose Crouch = new RestPose
        {
            HipPitch = 24, ChestPitch = 42, HeadPitch = 6,
            ThighL = V(-0.4f, 0.4f, 0.85f), ShinL = V(0, -0.85f, -0.5f), FlatL = true,
            ThighR = V(0.45f, 0.05f, 0.9f), ShinR = V(0, -0.65f, -0.75f),
            ArmL = V(-0.15f, -0.9f, 0.4f), ForeL = V(0, -0.95f, 0.25f),
            ArmR = V(0.35f, -0.6f, 0.7f), ForeR = V(-0.85f, 0.25f, 0.45f),
            WeaponR = V(-0.8f, 0.1f, 0.55f),
        };
    }
}
