#nullable enable
using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._Shitmed.PartStatus.Events;
using Robust.Client.UserInterface;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Asbestos.Medical;

[TestFixture]
public sealed class SelfCheckTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    /// <summary>
    /// Clicking the health doll prints a formatted message, without the tags as text.
    /// </summary>
    [Test]
    public async Task HasNoVisibleTags()
    {
        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new GetPartStatusEvent(Player)));
        await RunTicks(10);

        await Client.WaitAssertion(() =>
        {
            var chat = Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
            var message = chat.History.Select(x => x.Msg.WrappedMessage).LastOrDefault(x => x.Contains("injuries"));
            Assert.That(message, Is.Not.Null, "the self check is in the chat");

            var text = FormattedMessage.FromMarkupOrThrow(message!).ToString();
            Assert.That(text, Does.Contain("You check yourself for injuries."));
            Assert.That(text, Does.Contain("head is"));
            Assert.That(text, Does.Not.Contain("["), "no tags are left in the text");
        });
    }
}
