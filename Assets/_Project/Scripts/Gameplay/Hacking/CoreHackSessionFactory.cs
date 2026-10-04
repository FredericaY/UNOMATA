using Unomata.Core;

namespace Unomata.Gameplay
{
    public sealed class CoreHackSessionFactory : IHackSessionFactory
    {
        public HackSession Create(HackDifficultyConfig config) => new HackSession(config);
    }
}
