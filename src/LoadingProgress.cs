using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>
    /// Turns the loading stages into a value between 0 and 1.
    /// The game only reports the scene progress and the dungeon generation stage, so the share of each stage is an estimate.
    /// </summary>
    public static class LoadingProgress
    {
        private const float SceneShare = 0.6f;
        private const float SceneWaitShare = 0.05f;
        private const float DungeonShare = 0.25f;
        private const float FinishedShare = 0.99f;

        /// <summary>The engine stops at 0.9 once the scene is read, then activates it.</summary>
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
