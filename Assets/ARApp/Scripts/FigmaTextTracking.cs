using UnityEngine;
using UnityEngine.UI;

namespace RungChuongVang
{
    [RequireComponent(typeof(Text))]
    internal sealed class FigmaTextTracking : BaseMeshEffect
    {
        [SerializeField] internal float spacing;

        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive() || mesh.currentVertCount == 0 || spacing == 0 || !(graphic is Text text))
                return;

            string content = text.text;
            if (string.IsNullOrEmpty(content))
                return;

            var generator = text.cachedTextGenerator;
            var lines = generator.lines;
            int quads = mesh.currentVertCount / 4;
            int visibleLimit = Mathf.Min(content.Length, generator.characterCountVisible);

            // Unity's TextGenerator omits quads for whitespace characters, while
            // UILineInfo.startCharIdx indexes into the raw string.
            int expectedQuads = 0;
            for (int i = 0; i < visibleLimit; i++)
                if (!char.IsWhiteSpace(content[i]))
                    expectedQuads++;

            if (expectedQuads != quads)
                return;

            int alignment = (int)text.alignment % 3;
            UIVertex vertex = default;
            int quad = 0;

            for (int line = 0; line < lines.Count; line++)
            {
                int start = lines[line].startCharIdx;
                int end = line + 1 < lines.Count
                    ? Mathf.Min(lines[line + 1].startCharIdx, visibleLimit)
                    : visibleLimit;
                int tail = end;
                while (tail > start && char.IsWhiteSpace(content[tail - 1]))
                    tail--;
                float origin = (tail - start - 1) * alignment * 0.5f;

                for (int c = start; c < end && quad < quads; c++)
                {
                    if (char.IsWhiteSpace(content[c]))
                        continue;

                    float shift = (c - start - origin) * spacing;
                    for (int corner = 0; corner < 4; corner++)
                    {
                        int index = quad * 4 + corner;
                        mesh.PopulateUIVertex(ref vertex, index);
                        vertex.position.x += shift;
                        mesh.SetUIVertex(vertex, index);
                    }
                    quad++;
                }
            }
        }
    }
}
