using System;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using TerrariaApi.Server;
using TShockAPI;

namespace HomingRanger
{
    [ApiVersion(2, 1)]
    public class HomingRangerPlugin : TerrariaPlugin
    {
        public override string Name => "HomingRanger";
        public override string Author => "you";
        public override string Description => "Semua amunisi ranger milik player jadi homing. Proyektil musuh tidak terpengaruh.";
        public override Version Version => new Version(1, 0, 0);

        // Pengaturan
        private const float Range = 480f;      // jarak cari target (pixel, 16 px = 1 tile)
        private const float Turn = 0.14f;      // kekuatan belok per tick (0-1)
        private const int SyncEvery = 1;       // kirim update ke client tiap N tick (1 = tiap tick, duplikat visual paling singkat)

        private int _tick;
        private readonly bool[] _handled = new bool[1001];

        public HomingRangerPlugin(Main game) : base(game) { }

        public override void Initialize()
        {
            ServerApi.Hooks.GameUpdate.Register(this, OnUpdate);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                ServerApi.Hooks.GameUpdate.Deregister(this, OnUpdate);
            base.Dispose(disposing);
        }

        private static bool IsPlayerAmmo(Projectile p)
        {
            if (!p.active || !p.friendly || p.hostile) return false;      // hanya serangan player
            if (p.owner < 0 || p.owner >= Main.maxPlayers) return false;  // owner harus player
            if (!Main.player[p.owner].active) return false;
            // grappling hook & minion/sentry bukan amunisi (hook bisa ditembak sambil pegang busur/senapan)
            if (Main.projHook[p.type] || p.aiStyle == 7 || p.minion || p.sentry) return false;
            // player harus lagi memegang senjata yang memakai amunisi (busur, senapan, launcher, dll)
            if (Main.player[p.owner].HeldItem.useAmmo <= 0) return false;
            // dan proyektilnya sendiri harus bertipe amunisi: panah, peluru/dart/flare (aiStyle 1), roket (aiStyle 16)
            return p.arrow || p.aiStyle == 1 || p.aiStyle == 16;
        }

        private static NPC FindTarget(Projectile p)
        {
            NPC best = null;
            float bestDist = Range;
            for (int i = 0; i < Main.maxNPCs; i++)
            {
                NPC n = Main.npc[i];
                if (!n.active || !n.CanBeChasedBy(p)) continue;
                float d = Vector2.Distance(p.Center, n.Center);
                if (d >= bestDist) continue;
                if (!Collision.CanHit(p.position, p.width, p.height, n.position, n.width, n.height)) continue;
                bestDist = d;
                best = n;
            }
            return best;
        }

        private void OnUpdate(EventArgs args)
        {
            _tick++;
            bool sync = _tick % SyncEvery == 0;

            for (int i = 0; i < Main.maxProjectiles; i++)
            {
                Projectile p = Main.projectile[i];
                if (!p.active) { _handled[i] = false; continue; }
                if (!IsPlayerAmmo(p)) continue;

                // Pertama kali proyektil terlihat: hapus versi asli di HP pemilik secara instan,
                // lalu kirim ulang versi server supaya tidak ada duplikat yang nunggu delay.
                if (!_handled[i])
                {
                    _handled[i] = true;
                    NetMessage.SendData((int)PacketTypes.ProjectileDestroy, p.owner, -1, null, p.identity, p.owner);
                    NetMessage.SendData((int)PacketTypes.ProjectileNew, -1, -1, null, i);
                }

                float speed = p.velocity.Length();
                if (speed < 1f) continue;

                NPC target = FindTarget(p);
                if (target == null) continue;

                Vector2 dir = target.Center - p.Center;
                if (dir == Vector2.Zero) continue;
                dir.Normalize();

                Vector2 v = Vector2.Lerp(p.velocity, dir * speed, Turn);
                if (v == Vector2.Zero) continue;
                v.Normalize();
                p.velocity = v * speed; // kecepatan tetap, hanya arah yang berubah

                if (sync)
                    NetMessage.SendData((int)PacketTypes.ProjectileNew, -1, -1, null, i);
            }
        }
    }
}
