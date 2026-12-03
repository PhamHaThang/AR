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

            var lines = text.cachedTextGenerator.lines;
            int quads = mesh.currentVertCount / 4;
            int alignment = (int)text.alignment % 3;
            UIVertex vertex = default;

            for (int line = 0; line < lines.Count; line++)
            {
                int start = lines[line].startCharIdx;
                int end = line + 1 < lines.Count ? Mathf.Min(lines[line + 1].startCharIdx, quads) : quads;
                int tail = end;
                while (tail > start && tail <= text.text.Length && char.IsWhiteSpace(text.text[tail - 1]))
                    tail--;
                float origin = (tail - start - 1) * alignment * 0.5f;

                for (int glyph = start; glyph < end; glyph++)
                {
                    float shift = (glyph - start - origin) * spacing;
                    for (int corner = 0; corner < 4; corner++)
                    {
                        int index = glyph * 4 + corner;
                        mesh.PopulateUIVertex(ref vertex, index);
                        vertex.position.x += shift;
                        mesh.SetUIVertex(vertex, index);
                    }
                }
            }
        }
    }
}
