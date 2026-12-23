// posts the newest changelog entry (the one changelog.js just added) to a discord webhook
// DISCORD_WEBHOOK_URL comes from a repo secret, nothing is sent without it
const fs = require("fs");
const yaml = require("js-yaml");

// custom server emojis per change type, override with CHANGELOG_EMOJI_ADD etc.
const EMOJI = {
    Add: process.env.CHANGELOG_EMOJI_ADD || "<:as_plus:1585275496751562893>",
    Remove: process.env.CHANGELOG_EMOJI_REMOVE || "➖",
    Tweak: process.env.CHANGELOG_EMOJI_TWEAK || "🔧",
    Fix: process.env.CHANGELOG_EMOJI_FIX || "🐛",
};

async function main() {
    const webhook = process.env.DISCORD_WEBHOOK_URL;
    if (!webhook) {
        console.log("No discord webhook set, skipping");
        return;
    }

    const changelog = yaml.load(fs.readFileSync(`../../${process.env.CHANGELOG_DIR}`, "utf8"));
    const entries = changelog?.Entries ?? [];
    if (entries.length === 0)
        return;

    const entry = entries.reduce((a, b) => (b.id > a.id ? b : a));
    const lines = [`**${entry.author}** changed:`];
    for (const change of entry.changes)
        lines.push(`> ${EMOJI[change.type] ?? "❓"} ${change.message}`);

    const res = await fetch(webhook, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
            content: lines.join("\n").slice(0, 2000),
            allowed_mentions: { parse: [] }, // no pings, ever
            flags: 1 << 2, // no link embeds
        }),
    });

    if (!res.ok)
        throw new Error(`Discord answered ${res.status}: ${await res.text()}`);
    console.log(`Posted changelog entry ${entry.id} to discord`);
}

main().catch((e) => {
    // the entry is already pushed, a failed post shouldn't fail the job
    console.error(e);
});
