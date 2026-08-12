using System;
using System.IO;

namespace Legacy
{
    // Puerto fiel del formato binario real de mapas de Argentum Online 0.13.0
    // (.map + .inf + .dat), tal como lo lee Server/Codigo/FileIO.bas (CargarMapa),
    // fuente original incluida en este repo solo como referencia.
    static class CargaMapa
    {
        public static void CargarMapa(short ind, string MAPFl)
        {
            try
            {
                using (var mapStream = new FileStream(MAPFl + ".map", FileMode.Open, FileAccess.Read))
                using (var mapReader = new BinaryReader(mapStream))
                using (var infStream = new FileStream(MAPFl + ".inf", FileMode.Open, FileAccess.Read))
                using (var infReader = new BinaryReader(infStream))
                {
                    // Header del .map: version, cabecera fija (desc[255] + crc + magicword), y 4 shorts sin uso.
                    Declaraciones.MapInfo_Renamed[ind].MapVersion = mapReader.ReadInt16();
                    mapReader.ReadBytes(255);
                    mapReader.ReadInt32();
                    mapReader.ReadInt32();
                    mapReader.ReadInt16();
                    mapReader.ReadInt16();
                    mapReader.ReadInt16();
                    mapReader.ReadInt16();

                    // Header del .inf: 5 shorts sin uso.
                    infReader.ReadInt16();
                    infReader.ReadInt16();
                    infReader.ReadInt16();
                    infReader.ReadInt16();
                    infReader.ReadInt16();

                    for (short y = Declaraciones.YMinMapSize; y <= Declaraciones.YMaxMapSize; y++)
                    {
                        for (short x = Declaraciones.XMinMapSize; x <= Declaraciones.XMaxMapSize; x++)
                        {
                            ref var tile = ref Declaraciones.MapData[ind, x, y];

                            byte mapFlags = mapReader.ReadByte();

                            if ((mapFlags & 1) != 0)
                                tile.Blocked = 1;

                            tile.Graphic[1] = mapReader.ReadInt16();

                            if ((mapFlags & 2) != 0)
                                tile.Graphic[2] = mapReader.ReadInt16();

                            if ((mapFlags & 4) != 0)
                                tile.Graphic[3] = mapReader.ReadInt16();

                            if ((mapFlags & 8) != 0)
                                tile.Graphic[4] = mapReader.ReadInt16();

                            if ((mapFlags & 16) != 0)
                                tile.trigger = (Declaraciones.eTrigger)mapReader.ReadInt16();

                            byte infFlags = infReader.ReadByte();

                            if ((infFlags & 1) != 0)
                            {
                                tile.TileExit.Map = infReader.ReadInt16();
                                tile.TileExit.X = infReader.ReadInt16();
                                tile.TileExit.Y = infReader.ReadInt16();
                            }

                            if ((infFlags & 2) != 0)
                            {
                                short npcNumber = infReader.ReadInt16();
                                tile.NpcIndex = npcNumber;

                                if (npcNumber > 0)
                                {
                                    bool posOrig = Convert.ToInt32(Migration.ParseVal(General.LeerNPCs.GetValue("NPC" + npcNumber, "PosOrig"))) == 1;

                                    short npcIndex = NPCs.OpenNPC(npcNumber);
                                    tile.NpcIndex = npcIndex;

                                    if (posOrig)
                                    {
                                        Declaraciones.Npclist[npcIndex].Orig.Map = ind;
                                        Declaraciones.Npclist[npcIndex].Orig.X = x;
                                        Declaraciones.Npclist[npcIndex].Orig.Y = y;
                                    }

                                    Declaraciones.Npclist[npcIndex].Pos.Map = ind;
                                    Declaraciones.Npclist[npcIndex].Pos.X = x;
                                    Declaraciones.Npclist[npcIndex].Pos.Y = y;

                                    short argsndIndex = 0;
                                    NPCs.MakeNPCChar(true, ref argsndIndex, ref npcIndex, ind, x, y);
                                }
                            }

                            if ((infFlags & 4) != 0)
                            {
                                tile.ObjInfo.ObjIndex = infReader.ReadInt16();
                                tile.ObjInfo.Amount = infReader.ReadInt16();
                            }
                        }
                    }
                }

                // Metadata del mapa: archivo INI de texto separado (Mapa<ind>.dat), no binario.
                string datFile = MAPFl + ".dat";
                string section = "Mapa" + ind;
                int argEmptySpaces = 1024;

                ref var info = ref Declaraciones.MapInfo_Renamed[ind];
                info.name = ES.GetVar(datFile, section, "Name", EmptySpaces: ref argEmptySpaces);
                info.Music = ES.GetVar(datFile, section, "MusicNum", EmptySpaces: ref argEmptySpaces);
                info.MagiaSinEfecto = Convert.ToByte(Migration.ParseVal(ES.GetVar(datFile, section, "MagiaSinEfecto", EmptySpaces: ref argEmptySpaces)));
                info.InviSinEfecto = Convert.ToByte(Migration.ParseVal(ES.GetVar(datFile, section, "InviSinEfecto", EmptySpaces: ref argEmptySpaces)));
                info.ResuSinEfecto = Convert.ToByte(Migration.ParseVal(ES.GetVar(datFile, section, "ResuSinEfecto", EmptySpaces: ref argEmptySpaces)));
                info.NoEncriptarMP = Convert.ToByte(Migration.ParseVal(ES.GetVar(datFile, section, "NoEncriptarMP", EmptySpaces: ref argEmptySpaces)));
                info.RoboNpcsPermitido = Convert.ToByte(Migration.ParseVal(ES.GetVar(datFile, section, "RoboNpcsPermitido", EmptySpaces: ref argEmptySpaces)));

                // Replica textual del original: Pk=0 en el archivo => zona Pk habilitada.
                info.Pk = Convert.ToInt32(Migration.ParseVal(ES.GetVar(datFile, section, "Pk", EmptySpaces: ref argEmptySpaces))) == 0;

                info.Terreno = ES.GetVar(datFile, section, "Terreno", EmptySpaces: ref argEmptySpaces);
                info.Zona = ES.GetVar(datFile, section, "Zona", EmptySpaces: ref argEmptySpaces);
                info.Restringir = ES.GetVar(datFile, section, "Restringir", EmptySpaces: ref argEmptySpaces);
                info.BackUp = Convert.ToByte(Migration.ParseVal(ES.GetVar(datFile, section, "BACKUP", EmptySpaces: ref argEmptySpaces)));
            }
            catch (Exception ex)
            {
                Console.WriteLine("Error cargando mapa " + ind + ": " + ex.Message);
                throw;
            }
        }
    }
}
