namespace CidadeSandbox.World.Characters;

/// <summary>
/// Zonas de cor do corpo, na mesma ordem de ZONES em tools/blender/make_character.py.
/// Cada face do modelo guarda a sua zona na cor do vértice (R = zona / 32); o shader de
/// <see cref="CharacterMaterial"/> pinta cada zona com a cor da roupa que a cobre, ou da pele.
/// </summary>
public enum BodyZone
{
    Head,
    Hair,
    Neck,
    Chest,
    SleeveShort,   // metade de cima do braço (manga curta)
    SleeveUpper,   // metade de baixo do braço (manga longa)
    Forearm,
    Hand,
    Abdomen,
    Pelvis,
    ThighTop,      // short curto
    ThighMid,      // bermuda
    ThighLow,      // bermuda até o joelho
    Knee,
    Shin,
    Sock,          // parte de baixo da canela (meia)
    Foot,
    Fingers,       // dedos (luva sem dedos deixa à mostra)
    HairStyle,     // penteado (malha por cima da cabeça); Hair é o couro cabeludo embaixo dele
    Skirt,         // saia e vestidos (malha que une as pernas e fica por cima delas)
}
