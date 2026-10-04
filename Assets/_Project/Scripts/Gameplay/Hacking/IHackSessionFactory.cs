using QFramework;
using Unomata.Core;

namespace Unomata.Gameplay
{
    public interface IHackSessionFactory : IUtility
    {
        HackSession Create(HackDifficultyConfig config);
    }
}
