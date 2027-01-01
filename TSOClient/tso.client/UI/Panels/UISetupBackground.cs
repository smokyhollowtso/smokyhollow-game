using FSO.Client.GameContent;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common.Utils;
using FSO.Files;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.IO;
using System.Collections.Generic;
using FSO.Common.Rendering.Framework.Model;

namespace FSO.Client.UI.Panels
{
    public class UISetupBackground : UIContainer
    {
        public UIContainer BackgroundCtnr;
        public UIImage Background;

        public UISetupBackground()
        {
            var ScreenWidth = GlobalSettings.Default.GraphicsWidth;
            var ScreenHeight = GlobalSettings.Default.GraphicsHeight;

            BackgroundCtnr = new UIContainer();
            var scale = ScreenHeight / 600.0f;
            BackgroundCtnr.ScaleX = BackgroundCtnr.ScaleY = scale;

            /** Background image **/
            Texture2D setupTex;

            string[] splashes = null;

            try
            {
                splashes = File.ReadAllLines("Content/SplashScreens/list.txt");

                // Validate that the listed splash screens exist.
                for (int i = 0; i < splashes.Length; i++)
                {
                    string path = Path.Combine("Content/SplashScreens/", splashes[i]);

                    if (File.Exists(path))
                    {
                        splashes[i] = path;
                    }
                    else
                    {
                        // The list is not valid.
                        splashes = null;
                        break;
                    }
                }
            }
            catch (FileNotFoundException)
            {
                // Just attempt to load the regular setup.png.
            }
            catch (DirectoryNotFoundException)
            {
                // Just attempt to load the regular setup.png.
            }

            if (splashes != null && splashes.Length > 0)
            {
                Random rng = new Random();
                using (var logostrm = File.Open(splashes[rng.Next(splashes.Length)], FileMode.Open, FileAccess.Read, FileShare.Read))
                    setupTex = ImageLoader.FromStream(GameFacade.GraphicsDevice, logostrm);
            }
            else if (File.Exists("Content/setup.png")) //Compatible with the previous version
            {
                using (var logostrm = File.Open("Content/setup.png", FileMode.Open, FileAccess.Read, FileShare.Read))
                    setupTex = ImageLoader.FromStream(GameFacade.GraphicsDevice, logostrm);
            }

            else setupTex = GetTexture((ulong)FileIDs.UIFileIDs.setup);
            Background = new UIImage(setupTex);
            var bgScale = 600f / setupTex.Height;
            Background.SetSize(setupTex.Width * bgScale, 600);
            Background.X = (800 - bgScale * setupTex.Width) / 2;
            BackgroundCtnr.Add(Background);
            // Smoky Hollow: moving fireworks on the login screen around New Year's (Dec 30 - Jan 10).
            var today = DateTime.Now;
            if ((today.Month == 12 && today.Day >= 30) || (today.Month == 1 && today.Day <= 10))
                BackgroundCtnr.Add(new UIFireworks(Background.X, Background.Width));
            BackgroundCtnr.X = (ScreenWidth - (800 * scale)) / 2;

            Texture2D splashSeg;
            using (var logostrm = File.Open("Content/Textures/splashSeg.png", FileMode.Open, FileAccess.Read, FileShare.Read))
                splashSeg = ImageLoader.FromStream(GameFacade.GraphicsDevice, logostrm);

            BgEdge = new UIImage(splashSeg).With9Slice(64, 64, 1, 1);
            BackgroundCtnr.AddAt(0, BgEdge);
            BgEdge.Y = -1;
            BgEdge.X = Background.X - 64;
            BgEdge.SetSize(Background.Width + 64 * 2, ScreenHeight + 2);

            Add(BackgroundCtnr);
        }

        private UIImage BgEdge;

        public override void GameResized()
        {
            base.GameResized();

            var ScreenWidth = GlobalSettings.Default.GraphicsWidth;
            var ScreenHeight = GlobalSettings.Default.GraphicsHeight;

            var scale = ScreenHeight / 600.0f;
            var setupTex = Background.Texture;
            BackgroundCtnr.ScaleX = BackgroundCtnr.ScaleY = scale;
            var bgScale = 600f / setupTex.Height;
            Background.SetSize(setupTex.Width * bgScale, 600);
            Background.X = (800 - bgScale * setupTex.Width) / 2;
            BackgroundCtnr.X = (ScreenWidth - (800 * scale)) / 2;

            BgEdge.X = Background.X - 64;
            BgEdge.SetSize(Background.Width + 64 * 2, ScreenHeight + 2);
        }
        
        public override void Draw(UISpriteBatch batch)
        {
            var ScreenWidth = GlobalSettings.Default.GraphicsWidth;
            var ScreenHeight = GlobalSettings.Default.GraphicsHeight;

            DrawLocalTexture(batch, TextureGenerator.GetPxWhite(batch.GraphicsDevice), null, Vector2.Zero, new Vector2(ScreenWidth, ScreenHeight), new Color(0x09, 0x18, 0x2F), 0f);
            base.Draw(batch);
        }

    }

    /// <summary>
    /// Smoky Hollow: fireworks drawn over the setup background. Rockets rise from the ridge and burst
    /// into fading sparks. Works in the background's 600-tall local space, so it scales with the window.
    /// Sparks use premultiplied colour with zero alpha, which draws as additive light.
    /// </summary>
    public class UIFireworks : UIElement
    {
        private class Spark
        {
            public float X, Y, VX, VY, Life, MaxLife, Size;
            public Color Col;
            public bool Rocket;
            public float TargetY;
        }

        private readonly List<Spark> Sparks = new List<Spark>();
        private readonly Random Rng = new Random();
        private readonly float Left, Width;
        private float NextLaunch = 0.3f;
        private Texture2D Px;

        private static readonly Color[] Palette = {
            new Color(255, 90, 80), new Color(100, 190, 255), new Color(255, 205, 90), new Color(120, 255, 150),
            new Color(255, 120, 220), new Color(255, 240, 190), new Color(185, 145, 255), new Color(255, 160, 60)
        };

        public UIFireworks(float left, float width)
        {
            Left = left; Width = width;
        }

        private float R(float a, float b) { return a + (float)Rng.NextDouble() * (b - a); }

        private void Launch()
        {
            // pick a burst spot in the sky, keeping clear of the title and greeting
            float tx = 0, ty = 0;
            for (int i = 0; i < 10; i++)
            {
                tx = R(Left + 30, Left + Width - 30);
                ty = R(40, 240);
                if (!(tx > 60 && tx < 740 && ty < 180)) break;
            }
            var sx = tx + R(-30, 30);
            var sy = R(360, 420);
            var t = R(1.1f, 1.6f);
            Sparks.Add(new Spark
            {
                X = sx, Y = sy, VX = (tx - sx) / t, VY = (ty - sy) / t, Life = t, MaxLife = t, Size = 1.6f,
                Col = new Color(255, 225, 170), Rocket = true, TargetY = ty
            });
        }

        private void Burst(Spark r)
        {
            var col = Palette[Rng.Next(Palette.Length)];
            var col2 = Rng.Next(3) == 0 ? Palette[Rng.Next(Palette.Length)] : col;
            int n = Rng.Next(70, 100);
            var speed = R(85, 130);
            for (int i = 0; i < n; i++)
            {
                var a = (float)(Math.PI * 2 * i / n) + R(-0.05f, 0.05f);
                var sp = speed * R(0.7f, 1.05f);
                var life = R(1.6f, 2.4f);
                Sparks.Add(new Spark
                {
                    X = r.X, Y = r.Y, VX = (float)Math.Cos(a) * sp, VY = (float)Math.Sin(a) * sp,
                    Life = life, MaxLife = life, Size = R(1.3f, 2.0f), Col = (i % 2 == 0) ? col : col2
                });
            }
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            var dt = (float)Math.Min(0.05, state.Time.ElapsedGameTime.TotalSeconds);
            if (dt <= 0) return;

            NextLaunch -= dt;
            if (NextLaunch <= 0)
            {
                Launch();
                if (Rng.Next(3) == 0) Launch(); // sometimes two at once
                NextLaunch = R(0.5f, 1.3f);
            }

            for (int i = Sparks.Count - 1; i >= 0; i--)
            {
                var s = Sparks[i];
                s.Life -= dt;
                if (s.Rocket)
                {
                    s.X += s.VX * dt; s.Y += s.VY * dt;
                    if (s.Life <= 0) { Burst(s); Sparks.RemoveAt(i); }
                    continue;
                }
                s.VY += 38f * dt;             // gravity
                var drag = (float)Math.Pow(0.45, dt);
                s.VX *= drag; s.VY *= drag;
                s.X += s.VX * dt; s.Y += s.VY * dt;
                if (s.Life <= 0) Sparks.RemoveAt(i);
            }
        }

        private static Color Add(Color c, float a)
        {
            // premultiplied colour with zero alpha = additive light
            return new Color((byte)(c.R * a), (byte)(c.G * a), (byte)(c.B * a), (byte)0);
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            if (Px == null) Px = TextureGenerator.GetPxWhite(batch.GraphicsDevice);
            foreach (var s in Sparks)
            {
                if (s.Rocket)
                {
                    for (int k = 0; k < 6; k++)
                    {
                        var f = 1f - k / 6f;
                        var px = s.X - s.VX * 0.012f * k; var py = s.Y - s.VY * 0.012f * k;
                        DrawLocalTexture(batch, Px, null, new Vector2(px - 0.8f, py - 0.8f), new Vector2(1.6f, 1.6f), Add(s.Col, 0.8f * f));
                    }
                    continue;
                }
                var life = s.Life / s.MaxLife;        // 1 -> 0
                var a = life < 0.35f ? life / 0.35f : 1f;
                if (life < 0.25f && Rng.Next(3) == 0) a *= 0.3f; // twinkle as they die
                // short streak behind each spark
                for (int k = 3; k >= 1; k--)
                {
                    var px = s.X - s.VX * 0.03f * k; var py = s.Y - s.VY * 0.03f * k;
                    var sz = s.Size * 0.8f;
                    DrawLocalTexture(batch, Px, null, new Vector2(px - sz / 2, py - sz / 2), new Vector2(sz, sz), Add(s.Col, a * 0.25f * (4 - k)));
                }
                // soft glow + bright core
                var g = s.Size * 3f;
                DrawLocalTexture(batch, Px, null, new Vector2(s.X - g / 2, s.Y - g / 2), new Vector2(g, g), Add(s.Col, a * 0.22f));
                var c = s.Size;
                DrawLocalTexture(batch, Px, null, new Vector2(s.X - c / 2, s.Y - c / 2), new Vector2(c, c), Add(Color.Lerp(s.Col, Color.White, 0.3f * life), a));
            }
        }
    }
}
