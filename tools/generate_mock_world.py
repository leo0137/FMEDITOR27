#!/usr/bin/env python3
"""Erzeugt testdata/mock_world.json: eine fiktive, deterministische Spielwelt fuer den MockMemoryProvider.

Alle Namen sind frei erfunden. Werte sind Rohwerte wie im Speicher (Attribute 1-100, versteckte 1-20).
Aufruf:  python3 tools/generate_mock_world.py [--players-per-club 22] [--seed 27]
"""
import argparse
import datetime as dt
import json
import pathlib
import random

ROOT = pathlib.Path(__file__).resolve().parent.parent

NATIONS = [
    (1, "Deutschland", "GER", ["Jonas", "Lukas", "Felix", "Leon", "Maximilian", "Paul", "Tim", "Niklas", "Moritz", "Jannik"],
     ["Brenner", "Vogt", "Kessler", "Hartwig", "Lorenz", "Seidel", "Pohl", "Engel", "Busch", "Ritter"]),
    (2, "England", "ENG", ["Harry", "Oliver", "Jack", "George", "Callum", "Reece", "Mason", "Tyler", "Owen", "Lewis"],
     ["Ashdown", "Pembrook", "Whitlow", "Calder", "Fenwick", "Hollis", "Marlow", "Thackery", "Ainsley", "Brough"]),
    (3, "Spanien", "ESP", ["Pablo", "Sergio", "Álvaro", "Hugo", "Marcos", "Iker", "Raúl", "Adrián", "Dani", "Javi"],
     ["Ortega", "Salcedo", "Varela", "Montoya", "Herrera", "Quintana", "Lozano", "Arenas", "Peñalver", "Cuesta"]),
    (4, "Frankreich", "FRA", ["Théo", "Lucas", "Hugo", "Enzo", "Mathis", "Noah", "Rayan", "Axel", "Baptiste", "Clément"],
     ["Delmas", "Fournier", "Garnier", "Lacombe", "Marchand", "Perrin", "Roussel", "Vasseur", "Bonnet", "Chevalier"]),
    (5, "Italien", "ITA", ["Lorenzo", "Matteo", "Davide", "Alessio", "Federico", "Simone", "Riccardo", "Tommaso", "Nicolò", "Gabriele"],
     ["Bellandi", "Castori", "Ferraro", "Galli", "Lombardi", "Moretti", "Pellegrini", "Rinaldi", "Santoro", "Valli"]),
    (6, "Brasilien", "BRA", ["Thiago", "Gabriel", "Rafael", "Vinícius", "Matheus", "Igor", "Caio", "Renan", "Wesley", "Diego"],
     ["Araújo", "Barbosa", "Cardoso", "Fonseca", "Machado", "Nogueira", "Prado", "Rezende", "Teixeira", "Vieira"]),
    (7, "Niederlande", "NED", ["Daan", "Sem", "Milan", "Luuk", "Bram", "Thijs", "Jesse", "Ruben", "Stijn", "Joep"],
     ["Bakker", "de Groot", "Hendriks", "Jansen", "Kuipers", "Mulder", "van Dijkhuis", "Verbeek", "Visser", "Wouters"]),
    (8, "Österreich", "AUT", ["Florian", "Stefan", "Lukas", "David", "Matthias", "Sebastian", "Fabian", "Raphael", "Dominik", "Philipp"],
     ["Aigner", "Brandstätter", "Eder", "Gruber", "Hofer", "Lechner", "Moser", "Pichler", "Steiner", "Wallner"]),
]

# (id, Name, Kurzname, Nation, Reputation, Kontostand, Transferbudget, Gehaltsbudget/Woche, Basis-CA)
CLUBS = [
    (10, "SV Nordhafen", "Nordhafen", 1, 7200, 48_000_000, 25_000_000, 1_400_000, 135),
    (11, "FC Rheinau 04", "Rheinau", 1, 6100, 21_500_000, 9_000_000, 820_000, 118),
    (12, "Eintracht Waldstedt", "Waldstedt", 1, 4800, 6_300_000, 2_500_000, 410_000, 100),
    (13, "Kingsbridge Rovers", "Rovers", 2, 7600, 95_000_000, 60_000_000, 2_600_000, 140),
    (14, "Ashford Town", "Ashford", 2, 5500, 12_000_000, 6_000_000, 700_000, 112),
    (15, "Real Castellar CF", "Castellar", 3, 7400, 52_000_000, 30_000_000, 2_100_000, 138),
    (16, "CD Montealto", "Montealto", 3, 5200, -3_400_000, 0, 520_000, 105),
    (17, "Olympique Valmont", "Valmont", 4, 6600, 30_000_000, 14_000_000, 1_100_000, 125),
    (18, "AC Serravalle", "Serravalle", 5, 6900, 18_000_000, 11_000_000, 1_300_000, 128),
    (19, "EC Porto Verde", "Porto Verde", 6, 5900, 9_800_000, 4_000_000, 600_000, 115),
    (20, "VV Zeewijk", "Zeewijk", 7, 5300, 7_200_000, 3_000_000, 450_000, 108),
    (21, "SK Alpenrot", "Alpenrot", 8, 4600, 3_100_000, 1_200_000, 300_000, 98),
]

TECH = ["corners", "crossing", "dribbling", "finishing", "firstTouch", "freeKicks", "heading", "longShots",
        "longThrows", "marking", "passing", "penaltyTaking", "tackling", "technique"]
MENTAL = ["aggression", "anticipation", "bravery", "composure", "concentration", "decisions", "determination",
          "flair", "leadership", "offTheBall", "positioning", "teamwork", "vision", "workRate"]
PHYS = ["acceleration", "agility", "balance", "jumpingReach", "naturalFitness", "pace", "stamina", "strength"]
GK = ["aerialReach", "commandOfArea", "communication", "eccentricity", "handling", "kicking", "oneOnOnes",
      "punching", "reflexes", "rushingOut", "throwing"]
HIDDEN = ["consistency", "dirtiness", "importantMatches", "injuryProneness", "versatility",
          "adaptability", "ambition", "loyalty", "pressure", "professionalism", "sportsmanship", "temperament", "controversy"]

GAME_START = dt.date(2026, 7, 1)


def clamp(v, lo, hi):
    return max(lo, min(hi, int(round(v))))


def attr(rng, level, spread=12):
    """Rohwert 1-100 um ein Niveau herum."""
    return clamp(rng.gauss(level, spread), 1, 100)


def make_player(rng, pid, club, nation, goalkeeper):
    _, _, _, nation_id, _, _, _, _, base_ca = club
    _, _, _, first_names, last_names = nation
    age = rng.choices(range(16, 37), weights=[2, 3, 4, 5, 6, 7, 8, 8, 8, 8, 7, 7, 6, 6, 5, 4, 3, 2, 2, 1, 1])[0]
    peak = 1.0 if 24 <= age <= 30 else (0.80 + 0.025 * (age - 16) if age < 24 else 1.0 - 0.03 * (age - 30))
    ca = clamp(rng.gauss(base_ca, 14) * peak, 40, 195)
    growth = max(0, 26 - age) * rng.uniform(2.0, 5.5)
    pa = clamp(ca + growth + rng.uniform(0, 8), ca, 200)
    born = GAME_START - dt.timedelta(days=age * 365 + rng.randint(0, 364))
    level = ca * 0.38 + 12  # CA 160 -> ~73 (Anzeige ~15), CA 100 -> ~50 (Anzeige ~10)

    p = {
        "id": pid,
        "firstName": rng.choice(first_names),
        "lastName": rng.choice(last_names),
        "dateOfBirth": born.isoformat(),
        "nation": nation[0] if rng.random() < 0.8 else rng.choice(NATIONS)[0],
        "club": club[0],
        "currentAbility": ca,
        "potentialAbility": pa,
        "condition": rng.randint(6500, 10000),
        "morale": rng.randint(35, 100),
    }
    if rng.random() < 0.04:
        p["commonName"] = p["firstName"][:3] + "inho" if nation_id == 6 else p["lastName"]
    for name in TECH + MENTAL + PHYS:
        p[name] = attr(rng, level * (0.45 if goalkeeper and name in TECH else 1.0))
    for name in GK:
        p[name] = attr(rng, level * (1.15 if goalkeeper else 0.12), spread=8 if not goalkeeper else 12)
    for name in HIDDEN:
        p[name] = clamp(rng.gauss(11, 4), 1, 20)
    return p


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--players-per-club", type=int, default=22)
    parser.add_argument("--seed", type=int, default=27)
    parser.add_argument("--out", default=str(ROOT / "testdata" / "mock_world.json"))
    args = parser.parse_args()
    rng = random.Random(args.seed)

    nations_by_id = {n[0]: n for n in NATIONS}
    players = []
    pid = 1000
    for club in CLUBS:
        home = nations_by_id[club[3]]
        for i in range(args.players_per_club):
            nation = home if rng.random() < 0.7 else rng.choice(NATIONS)
            players.append(make_player(rng, pid, club, nation, goalkeeper=i < 3))
            pid += 1

    world = {
        "description": "Fiktive Testwelt fuer den MockMemoryProvider (generiert von tools/generate_mock_world.py). "
                       "Werte sind Rohwerte wie im Speicher; Referenzen zeigen per id auf andere Objekte.",
        "gameDate": GAME_START.isoformat(),
        "objects": {
            "Nation": [{"id": n[0], "name": n[1], "shortName": n[2]} for n in NATIONS],
            "Club": [{"id": c[0], "name": c[1], "shortName": c[2], "nation": c[3], "reputation": c[4],
                      "balance": c[5], "transferBudget": c[6], "wageBudget": c[7]} for c in CLUBS],
            "Player": players,
        },
    }
    out = pathlib.Path(args.out)
    out.write_text(json.dumps(world, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    print(f"{out}: {len(NATIONS)} Nationen, {len(CLUBS)} Vereine, {len(players)} Spieler")


if __name__ == "__main__":
    main()
