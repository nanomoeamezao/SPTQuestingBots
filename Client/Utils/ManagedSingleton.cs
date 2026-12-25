namespace QuestingBots.Utils
{
    internal static class ManagedSingleton<T> where T : class
    {
        public static T Instance { get; private set; } = null!;
        public static bool Instantiated => Instance != null;

        public static void Create(T instance) => Instance = instance;

        public static void Release() => Instance = null!;
    }
}
