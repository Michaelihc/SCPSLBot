#nullable enable
using System;
using InventorySystem.Items;
using LabApi.Features.Wrappers;
using UnityEngine;

namespace SCPSLBot.Warmup;

internal sealed partial class PracticeRoom
{
    private void OpenSupplies(Action<Player, Vector3, ItemType, string> take)
    {
        // The rear wall faces the starting line. The two extra props are for human disguises.
        int count = Guard ? 4 : Supplies.Length;
        float width = count * 1.8f;
        var accent = Guard ? Teal : Gold;
        Block(new(0, 0.45f, -11.85f), new(width, 0.9f, 1.2f), Steel);
        Block(new(0, 0.91f, -11.85f), new(width + 0.1f, 0.08f, 1.3f), Slate);
        Block(new(0, 0.8f, -11.23f), new(width, 0.05f, 0.04f), accent, false);
        string key = Guard ? "<color=#87F3E0>按住 E</color>" : "<color=#FFCF74>按住 E</color>";
        foreach (int side in new[] { -1, 1 })
            Light(new(side * width * 0.26f, 2.65f, -10.9f), 58, 4);

        for (int i = 0; i < count; i++)
        {
            var (type, name, scale) = Supplies[i];
            float x = (count - 1 - 2 * i) * 0.9f;
            var local = new Vector3(x, 1.18f, -11.67f);
            Block(new(x, 0.97f, -11.72f), new(1.47f, 0.04f, 0.84f), Steel, false);
            Block(new(x, 1.69f, -12.49f), new(1.65f, 0.42f, 0.08f), Slate, false);
            Sign(new(x, 1.69f, -12.42f), 0.25f, $"{key}   {name}", 180);
            // A shared pickup's native search locks it for one person. Give each
            // plinth its own multi-user interaction and keep the display locked.
            Display(Origin + local, type, scale);
            Button(local, new(1.48f, 0.72f, 0.88f), 0.32f, p => take(p, Origin + local, type, name));
        }
    }
}
