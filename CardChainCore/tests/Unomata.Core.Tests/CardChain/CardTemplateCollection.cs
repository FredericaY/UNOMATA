using Xunit;

namespace Unomata.Core.Tests.CardChain;

// Tests that deliberately mutate legacy public templates must not race other tests.
[CollectionDefinition("Card templates", DisableParallelization = true)]
public sealed class CardTemplateCollection { }
