using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>
    /// 로딩 단계를 0에서 1까지의 값으로 바꾼다.
    /// 게임이 알려 주는 것은 장면 진행률과 던전 생성 단계뿐이라 단계별 비중은 어림값이다.
    /// </summary>
    public static class LoadingProgress
    {
        private const float SceneShare = 0.6f;
        private const float SceneWaitShare = 0.05f;
        private const float DungeonShare = 0.25f;
        private const float FinishedShare = 0.99f;

        /// <summary>엔진은 장면을 다 읽으면 0.9에서 멈췄다가 장면을 켠다.</summary>
        private const float SceneReadComplete = 0.9f;

        private const float DungeonStages = 8f;

        public static float Scene(float operationProgress)
        {
            return SceneShare * Mathf.Clamp01(operationProgress / SceneReadComplete);
        }

        public static float WaitingForScene(int loaded, int players)
        {
            return SceneShare + SceneWaitShare * Fraction(loaded, players);
        }

        public static float Dungeon(int stage)
        {
            return SceneShare + SceneWaitShare + DungeonShare * Mathf.Clamp01(stage / DungeonStages);
        }

        public static float WaitingForDungeon(int finished, int players)
        {
            float start = Dungeon((int)DungeonStages);
            return start + (FinishedShare - start) * Fraction(finished, players);
        }

        private static float Fraction(int count, int total)
        {
            return total <= 0 ? 0f : Mathf.Clamp01((float)count / total);
        }
    }
}
