#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-or-later
"""Builds src/Modules/Identity/OpenPos.Modules.Identity.Infrastructure/Seed/compromised-passwords.txt.gz.

The embedded list is what the password policy (SEG-03 RN-1) checks passwords against. Only entries with at least 10 characters
matter, because shorter passwords are already rejected by the minimum length.

Usage:
  scripts/build-compromised-passwords.py                      # regenerate the seed list shipped in the repository
  scripts/build-compromised-passwords.py list1.txt list2.txt  # add your own lists (one password per line), e.g. a 100k
                                                              # "most common passwords" list you trust

The shipped list is a generated seed set (common bases combined with the usual suffixes, number sequences and keyboard walks, in
English and Spanish), NOT an export of a breach corpus. Replace or extend it with a real top-10k/100k list for production use.
"""
import gzip
import itertools
import pathlib
import sys

OUT = pathlib.Path(__file__).resolve().parent.parent / "src/Modules/Identity/OpenPos.Modules.Identity.Infrastructure/Seed/compromised-passwords.txt.gz"
MIN_LEN = 10

BASES = """
password passw0rd p4ssword p@ssword p@ssw0rd pass pass123 passwd passphrase secret secreto contrasena contraseña clave claves
qwerty qwertyuiop qwertyui asdfgh asdfghjkl asdfghjk zxcvbnm zxcvbn azerty qazwsx qazwsxedc 1qaz2wsx 1q2w3e4r 1q2w3e4r5t 1qazxsw2 zaq12wsx
admin administrator administrador root user usuario test testing tester guest demo default changeme change letmein welcome bienvenido
login master manager superuser supervisor cajero caja tienda negocio ventas venta pos openpos openpos2026 tendero comercio
iloveyou teamo tequiero teamomucho loveyou lovely love amor amorcito mivida micorazon corazon princess princesa angel angelito dulce
sunshine monkey dragon shadow superman batman spiderman ironman captain naruto pokemon mario zelda starwars matrix hello hola holamundo
football futbol baseball basketball soccer hockey tennis golf nacional millonarios santafe america junior medellin bogota colombia cali
barranquilla cartagena bucaramanga cucuta pereira manizales boyaca antioquia cundinamarca venezuela mexico argentina espana peru chile
ecuador panama brasil madrid barcelona realmadrid boca river juventus liverpool chelsea arsenal ferrari mercedes porsche toyota mazda
michael jennifer jessica ashley daniel andrea carlos maria jose juan luis pedro pablo miguel diego santiago sebastian andres camilo
felipe david alejandro fernando ricardo eduardo javier sofia valentina isabella camila daniela natalia carolina paola laura juliana
trustno1 whatever freedom killer hunter buster thomas robert george charlie samantha jordan taylor anthony joshua amanda nicole
chocolate cookie cookies banana mango coffee cafe pizza hamburguesa tigre leon lobo perro gato mascota bonita hermosa guapo guapa
internet computer computador laptop windows linux google facebook instagram whatsapp twitter youtube netflix amazon paypal apple samsung
mypassword mipassword micontrasena miclave tuclave tupassword nuevaclave newpassword newpass temporal temporary temp123 default123
abc123 abcdef abcdefg abcdefgh abcd1234 aaaaaa zzzzzz mmmmmm asdasd asdasdasd qweasd qweasdzxc qweqwe wasd wasdwasd poiuytrewq lkjhgfdsa
q1w2e3r4 q1w2e3r4t5 qwer1234 asdf1234 zxcv1234 1234qwer a1b2c3d4 a1b2c3 qwe123 asd123 zxc123 iloveu loveme meloveyou fuckyou fuckoff
""".split()

SUFFIXES = ["", "1", "12", "123", "1234", "12345", "123456", "1234567", "12345678", "123456789", "1234567890", "!", "!!", "!1", "@123", "#123",
            "69", "007", "321", "000", "111", "777", "2020", "2021", "2022", "2023", "2024", "2025", "2026"]

PREFIXES = ["", "my", "mi"]

SEQUENCES = ["1234567890", "0123456789", "9876543210", "0987654321", "12345678901", "123456789012", "1234567890123", "12345678901234",
             "123456789123456789", "1122334455", "1212121212", "1231231231", "123123123123", "0000000000", "1111111111", "2222222222",
             "3333333333", "4444444444", "5555555555", "6666666666", "7777777777", "8888888888", "9999999999", "00000000000", "11111111111",
             "000000000000", "111111111111", "123456123456", "654321654321", "147258369", "1472583690", "147258369147258369", "159753456852",
             "1597534568520", "741852963", "7418529630", "963852741", "9638527410", "1357924680", "2468013579", "1029384756", "0192837465",
             "1357913579", "2468024680", "1020304050", "1010101010", "5656565656", "1313131313", "9090909090", "1234554321", "123454321",
             "12345654321", "1234321234", "123456abc", "abcdefghij", "abcdefghijk", "abcdefghijklmnopqrstuvwxyz", "zyxwvutsrqponmlkjihgfedcba",
             "qwertyuiopasdfghjklzxcvbnm", "qwertyuiopasdf", "asdfghjklzxcvbnm", "qazwsxedcrfvtgb", "1qaz2wsx3edc", "1qaz2wsx3edc4rfv",
             "zaq1xsw2cde3", "!qaz2wsx", "qwerty123456", "qwertyuiop123", "qwertyuiop1234", "asdfghjkl123", "1q2w3e4r5t6y", "q1w2e3r4t5y6",
             "1qazxsw23edc", "qweasdzxc123", "poiuytrewq1", "mnbvcxzlkjhgfdsa", "lkjhgfdsapoiuytrewq", "0okm9ijn8uhb", "1234qwerasdfzxcv",
             "qwertyasdfgh", "asdfgh123456", "zxcvbnm123", "zxcvbnm1234", "zxcvbnm12345", "iloveyou123", "iloveyou1234", "iloveyou12345",
             "iloveyou123456", "iloveyou2026", "iloveyouforever", "iloveyoutoo", "iloveyoumom", "ilovemyfamily", "ilovemyself", "ilovemylife",
             "ilovemydog", "ilovemycat", "ilovejesus", "godisgood", "godbless", "jesuschrist", "jesusislord", "diosesamor", "diosteama",
             "diosmeama", "diosmiopadre", "tequieromucho", "tequieromama", "tequieromipapa", "teamomivida", "teamomuchisimo", "teextraño",
             "miamor123", "mivida123", "micorazon123", "elamordemivida", "todoesposible", "contrasena123", "contraseña123", "contrasena1234",
             "contraseña1234", "contrasena2026", "contrasena2025", "contraseña2026", "contraseña2025", "claveclave12", "clavesecreta",
             "clavesegura", "passwordpassword", "passwordpassword1", "password12345", "password123456", "password1234567", "password!234",
             "password@123", "password#123", "password2024", "password2025", "password2026", "p@ssw0rd123", "p@ssword123", "p@ssw0rd1234",
             "pa$$word123", "pa$$w0rd123", "passw0rd123", "passw0rd1234", "pass1234567", "adminadmin", "adminadmin1", "admin12345", "admin123456",
             "admin1234567", "admin@12345", "admin@123456", "administrator1", "administrator123", "administrador1", "administrador123",
             "administrador2026", "superadmin1", "superadmin123", "rootroot", "rootroot123", "root123456", "toor123456", "usuario123", "usuario1234",
             "usuario12345", "usuario123456", "cajero1234", "cajero12345", "cajero123456", "supervisor1", "supervisor123", "supervisor1234",
             "tienda12345", "tienda123456", "negocio123", "negocio1234", "negocio12345", "ventas12345", "ventas123456", "openpos123", "openpos1234",
             "openpos12345", "openpos123456", "openpos2026!", "openposadmin", "testtest123", "test123456", "test1234567", "testing123", "testing1234",
             "welcome123", "welcome1234", "welcome12345", "welcome2026", "welcome@123", "bienvenido1", "bienvenido123", "bienvenido2026", "letmein123",
             "letmein1234", "letmein12345", "changeme123", "changeme1234", "changeme12345", "changeme!", "newpassword1", "newpassword123", "nuevaclave1",
             "nuevaclave123", "temporal123", "temporal1234", "temp1234567", "default1234", "guest12345", "guest123456", "demo123456", "demo1234567"]


def generate() -> set[str]:
    out = set(SEQUENCES)
    for prefix, base, suffix in itertools.product(PREFIXES, BASES, SUFFIXES):
        out.add((prefix + base + suffix).lower())
    # base repeated: passwordpassword, qwertyqwerty, ...
    for base in BASES:
        out.add(base * 2)
        out.add(base * 3)
    return {p for p in out if len(p) >= MIN_LEN}


def main(argv: list[str]) -> None:
    passwords = generate()
    for path in argv:
        with open(path, encoding="utf-8", errors="ignore") as handle:
            for line in handle:
                candidate = line.strip().lower()
                if len(candidate) >= MIN_LEN:
                    passwords.add(candidate)

    ordered = sorted(passwords)
    OUT.parent.mkdir(parents=True, exist_ok=True)
    with gzip.GzipFile(OUT, "wb", mtime=0) as gz:
        gz.write(("\n".join(ordered) + "\n").encode("utf-8"))
    print(f"{len(ordered)} entries written to {OUT} ({OUT.stat().st_size} bytes)")


if __name__ == "__main__":
    main(sys.argv[1:])
