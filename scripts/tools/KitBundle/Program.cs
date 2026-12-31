// Builds Rask.Old's script engines from npm's registry, with no npm and no Node, and its icons and flags.
//
//   editor   src/Rask.Old/Resources/editor   Tiptap behind Ui.Editor -> Resources/ui-editor.js
//   phone    src/Rask.Old/Resources/phone    intl-tel-input behind Ui.Phone -> Resources/ui-phone.js, ui-phone-utils.js
//   icons    src/Rask.Old/Ui.IconName.cs, UiIconPaths.g.cs: every icon of npm's latest heroicons
//   flags    src/Rask.Old/Flags, UiFlagRegistry.g.cs: every flag of npm's latest country-flag-icons
//
// Each engine's bundle.json pins what it bundles; bundle-lock.json locks the whole tree (every package, its
// node_modules path, tarball and SHA-512). A build installs exactly the lock — each tarball checked against its
// digest, no install script run — and bundles the entry with the native esbuild the Rask build uses. The kit's own
// build never runs this: the bundles are committed. Run it after changing an engine's .ts or its bundle.json.
//
// Usage:  dotnet run --project scripts/tools/KitBundle -- build  editor|phone            # bundle what is locked
//         dotnet run --project scripts/tools/KitBundle -- lock   editor|phone            # re-lock bundle.json
//         dotnet run --project scripts/tools/KitBundle -- icons|flags [--check]      # take npm's latest release
//
// scripts/upstream/follow.sh runs `icons` and `flags` every day (scripts/upstream/followers.json). The engines are held:
// move a pin in bundle.json, then `lock` and `build`.

using KitBundle;

var art = args is ["icons" or "flags", ..];
if (!art && (args.Length < 2 || args[0] is not ("build" or "lock")))
{
    Console.Error.WriteLine("usage: KitBundle build|lock editor|phone, or KitBundle icons|flags [--check]");
    return 2;
}

var label = $"kit bundle {(art ? args[0] : args[1])}";
try
{
    if (art)
    {
        var check = args.Contains("--check");
        return args[0] == "icons" ? await Icons.Run(check) : await Flags.Run(check);
    }

    var engine = Engine.Named(args[1]);
    await (args[0] == "build" ? engine.Build() : engine.Lock());
    return 0;
}
catch (UnansweredException unanswered)
{
    // A registry that is down, slow or limiting is tomorrow's run for a follower: 75, which upstream-follow.yml keeps
    // apart from "nothing moved" (scripts/upstream/upstream.py, UNANSWERED); --check has nothing to compare, 0; by
    // hand, it is a failure.
    Console.Error.WriteLine($"{label}: {unanswered.Message}{(art ? "; leaving the files as they are." : ".")}");
    return !art ? 1 : args.Contains("--check") ? 0 : 75;
}
catch (KitBundleException failure)
{
    Console.Error.WriteLine($"{label}: {failure.Message}");
    return 1;
}
