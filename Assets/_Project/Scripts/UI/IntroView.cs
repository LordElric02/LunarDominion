using LunarDominion.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LunarDominion.UI
{
    /// <summary>Opening cinematic (2026-11-30, Patrick; script:
    /// files/Lunar-Dominion-Opening-Cinematic.md). Seven
    /// transmission cards narrated by Commander Elena Reyes,
    /// played once on a first-ever start: Splash, then this,
    /// then Dr. Mbenga's tour. GameState.IntroState carries
    /// the position: -1 = the cinematic never applies (every
    /// save that predates it loads -1), 0 = pending (NewGame),
    /// 1 = seen or skipped. SKIP is live from the first frame;
    /// a tap advances the card; a card also advances itself
    /// when the voice line ends plus a short hold. Card 4
    /// opens with a beat of quiet before its line. Card 7
    /// ends in beats: the line, her signature, the title.
    /// Missing art or clips fail silent (black card, timed
    /// hold), so a first start can never soft-lock here.
    /// The view polls the state like the tour does, so a DEV
    /// reset (which swaps in a fresh GameState) re-arms it
    /// in-session.</summary>
    public class IntroView : MonoBehaviour
    {
        private static readonly string[] Lines =
        {
            "We have travelled beyond the mapped territories of our civilization, to a moon that appears untouched by intelligent life.",
            "Our surveys confirmed what brought us here: rich mineral deposits, and energy signatures unlike anything in the catalogues.",
            "We have established our first settlement. Our orders are straightforward: build, explore, research — and secure this moon for the generations that follow.",
            "There is, however, something we cannot explain.",
            "Beneath the surface, our instruments have detected an energy network extending far beyond the limits of our survey. It is artificial. Something built this place — and left it running.",
            "Twice now, our survey pulses have been answered. Something down there knows we are here.",
            "We are not alone in the dark beneath this surface, Commander. I intend to find out why."
        };

        private const int CardCount = 7;
        private const int QuietCard = 3;      // Card 4 (0-based 3)
        private const float QuietSeconds = 1.4f;
        private const float HoldAfterVoice = 1.6f;

        private GameController _controller;
        private GameObject _root;
        private RawImage _backdrop;
        private Text _lineText;
        private Text _signature;
        private Text _title;
        private AudioSource _voice;
        private bool _ducked;

        private int _card = -1;
        private float _cardTime;
        private float _advanceAt;
        private bool _lineShown;
        private int _lastPhase;               // card 7: 0 line, 1 signature, 2 title
        private bool _started;                // first card begun (post-splash)
        private GameState _playedForState;    // the state object this play belongs to

        public bool IsPlaying { get; private set; }

        // Bootstrap wiring: the splash destroys itself when
        // done, so a fake-null check reads as "gone".
        public System.Func<bool> SplashGone;
        public System.Action<bool> SetMusicDucked;
        public System.Action OnStarted;
        public System.Action OnFinished;

        public void Build(GameController controller)
        {
            _controller = controller;

            var canvas = UIHelpers.CreateCanvas("IntroCanvas");
            canvas.sortingOrder = 90;   // under the splash (100), over the game
            _root = canvas.gameObject;

            UIHelpers.Panel(_root, "Background", Color.black,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            var bgGo = new GameObject("Backdrop", typeof(RectTransform));
            bgGo.transform.SetParent(_root.transform, false);
            _backdrop = bgGo.AddComponent<RawImage>();
            _backdrop.color = Color.white;
            var bgRt = _backdrop.rectTransform;
            bgRt.anchorMin = new Vector2(-0.04f, -0.04f);
            bgRt.anchorMax = new Vector2(1.04f, 1.04f);
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;

            var header = UIHelpers.LabelInRect(_root, "Header",
                "EXPEDITION COMMAND — MISSION LOG 001 · VESPER", 20,
                new Color(0.55f, 0.75f, 0.9f),
                new Rect(0.1f, 0.925f, 0.9f, 0.97f), TextAnchor.MiddleCenter);
            header.verticalOverflow = VerticalWrapMode.Overflow;

            _lineText = UIHelpers.LabelInRect(_root, "Line", "", 34, Color.white,
                new Rect(0.14f, 0.09f, 0.86f, 0.33f), TextAnchor.MiddleCenter);
            _lineText.verticalOverflow = VerticalWrapMode.Overflow;

            _signature = UIHelpers.LabelInRect(_root, "Signature",
                "— Cmdr. Elena Reyes", 26, new Color(1f, 0.84f, 0.4f),
                new Rect(0.14f, 0.35f, 0.86f, 0.42f), TextAnchor.MiddleCenter);
            _signature.verticalOverflow = VerticalWrapMode.Overflow;
            _signature.gameObject.SetActive(false);

            _title = UIHelpers.LabelInRect(_root, "Title", "LUNAR DOMINION", 64,
                Color.white, new Rect(0.1f, 0.44f, 0.9f, 0.58f),
                TextAnchor.MiddleCenter);
            _title.verticalOverflow = VerticalWrapMode.Overflow;
            _title.gameObject.SetActive(false);

            // Full-screen invisible advance button; the SKIP
            // button is created after it so it draws (and
            // taps) above.
            var tapGo = new GameObject("Advance", typeof(RectTransform));
            tapGo.transform.SetParent(_root.transform, false);
            var tapImg = tapGo.AddComponent<Image>();
            tapImg.color = new Color(0, 0, 0, 0);
            var tapBtn = tapGo.AddComponent<Button>();
            tapBtn.targetGraphic = tapImg;
            tapBtn.onClick.AddListener(OnAdvanceTap);
            var tapRt = tapGo.GetComponent<RectTransform>();
            tapRt.anchorMin = Vector2.zero;
            tapRt.anchorMax = Vector2.one;
            tapRt.offsetMin = Vector2.zero;
            tapRt.offsetMax = Vector2.zero;

            var skip = UIHelpers.Button(_root, "Skip", "SKIP ▸", 20,
                new Color(0.07f, 0.09f, 0.11f, 0.85f), Color.white);
            skip.onClick.AddListener(Finish);
            var skipRt = skip.GetComponent<RectTransform>();
            skipRt.anchorMin = new Vector2(0.905f, 0.90f);
            skipRt.anchorMax = new Vector2(0.992f, 0.965f);
            skipRt.offsetMin = Vector2.zero;
            skipRt.offsetMax = Vector2.zero;

            _voice = gameObject.AddComponent<AudioSource>();
            _voice.playOnAwake = false;

            _root.SetActive(false);
        }

        private void Update()
        {
            if (_controller == null || _controller.State == null) return;

            if (!IsPlaying)
            {
                var state = _controller.State;
                if (state.IntroState == 0 && !ReferenceEquals(state, _playedForState))
                    Begin();
                return;
            }

            if (!_started)
            {
                if (SplashGone != null && !SplashGone()) return;
                _started = true;
                StartCard(0);
                return;
            }

            _cardTime += Time.deltaTime;

            // Slow push-in on the backdrop.
            float s = 1f + Mathf.Min(0.07f, _cardTime * 0.006f);
            _backdrop.rectTransform.localScale = new Vector3(s, s, 1f);

            // Card 4's line arrives after its beat of quiet.
            if (_card == QuietCard && !_lineShown && _cardTime >= QuietSeconds)
                ShowLineAndVoice();

            // A line that finishes on its own releases the duck.
            if (_ducked && _voice != null && !_voice.isPlaying)
                Unduck();

            if (_cardTime >= _advanceAt) Advance();
        }

        private void Begin()
        {
            IsPlaying = true;
            _playedForState = _controller.State;
            _started = false;
            _card = -1;
            _root.SetActive(true);
            if (OnStarted != null) OnStarted();
        }

        private void StartCard(int card)
        {
            StopVoice();
            _card = card;
            _cardTime = 0f;
            _lastPhase = 0;
            _lineShown = false;
            _signature.gameObject.SetActive(false);
            _title.gameObject.SetActive(false);
            _backdrop.rectTransform.localScale = Vector3.one;
            _backdrop.texture = Resources.Load<Texture2D>(
                "Textures/Intro/intro_bg_0" + (card + 1));
            _lineText.text = "";
            _advanceAt = float.MaxValue;   // until the line is shown

            if (card != QuietCard) ShowLineAndVoice();
        }

        private void ShowLineAndVoice()
        {
            _lineShown = true;
            _lineText.text = Lines[_card];
            var clip = Resources.Load<AudioClip>(
                "Audio/Intro/intro_0" + (_card + 1));
            if (clip != null)
            {
                _voice.clip = clip;
                _voice.Play();
                _ducked = true;
                if (SetMusicDucked != null) SetMusicDucked(true);
                _advanceAt = _cardTime + clip.length + HoldAfterVoice;
            }
            else
            {
                _advanceAt = _cardTime + Mathf.Max(4.5f, Lines[_card].Length * 0.075f);
            }
        }

        private void Advance()
        {
            if (_card < CardCount - 1)
            {
                StartCard(_card + 1);
                return;
            }
            // Card 7's closing beats.
            StopVoice();
            if (_lastPhase == 0)
            {
                _lastPhase = 1;
                _signature.gameObject.SetActive(true);
                _advanceAt = _cardTime + 1.6f;
            }
            else if (_lastPhase == 1)
            {
                _lastPhase = 2;
                _title.gameObject.SetActive(true);
                _advanceAt = _cardTime + 2.4f;
            }
            else
            {
                Finish();
            }
        }

        private void OnAdvanceTap()
        {
            if (!IsPlaying || !_started) return;
            if (_card == QuietCard && !_lineShown)
            {
                ShowLineAndVoice();
                return;
            }
            Advance();
        }

        private void StopVoice()
        {
            if (_voice != null && _voice.isPlaying) _voice.Stop();
            Unduck();
        }

        private void Unduck()
        {
            if (!_ducked) return;
            _ducked = false;
            if (SetMusicDucked != null) SetMusicDucked(false);
        }

        private void Finish()
        {
            if (!IsPlaying) return;
            IsPlaying = false;
            StopVoice();
            _root.SetActive(false);
            if (OnFinished != null) OnFinished();
        }
    }
}
