using UnityEngine;

// Critical strike rules, WoW-style: melee crits deal double damage, spell crits 150%.
public static class Crit
{
    public static float PlayerChance = 0.15f;   // fallback only; the player's real crit chance lives in PlayerStats
    public static float MonsterChance = 0.05f;  // 5% for monster hits on the player

    public static float Roll(float baseDamage, float chance, bool spell, out bool crit)
    {
        crit = Random.value < chance;
        return Mathf.Round(crit ? baseDamage * (spell ? 1.5f : 2f) : baseDamage);
    }
}
