using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace ReadBible
{
    /// <summary>
    /// 흰 글씨 + 검정 외곽선(Stroke)을 지원하는 커스텀 텍스트 컨트롤.
    /// WPF 기본 TextBlock은 텍스트 외곽선을 지원하지 않아 직접 구현.
    /// </summary>
    public class OutlinedTextBlock : FrameworkElement
    {
        // ── Dependency Properties ──────────────────────────────────
        public static readonly DependencyProperty TextProperty =
            DependencyProperty.Register("Text", typeof(string), typeof(OutlinedTextBlock),
                new FrameworkPropertyMetadata(string.Empty,
                    FrameworkPropertyMetadataOptions.AffectsRender |
                    FrameworkPropertyMetadataOptions.AffectsMeasure));

        public static readonly DependencyProperty FontSizeProperty =
            DependencyProperty.Register("FontSize", typeof(double), typeof(OutlinedTextBlock),
                new FrameworkPropertyMetadata(14.0,
                    FrameworkPropertyMetadataOptions.AffectsRender |
                    FrameworkPropertyMetadataOptions.AffectsMeasure));

        public static readonly DependencyProperty FontWeightProperty =
            DependencyProperty.Register("FontWeight", typeof(FontWeight), typeof(OutlinedTextBlock),
                new FrameworkPropertyMetadata(FontWeights.Normal,
                    FrameworkPropertyMetadataOptions.AffectsRender |
                    FrameworkPropertyMetadataOptions.AffectsMeasure));

        public static readonly DependencyProperty TextAlignmentProperty =
            DependencyProperty.Register("TextAlignment", typeof(TextAlignment), typeof(OutlinedTextBlock),
                new FrameworkPropertyMetadata(TextAlignment.Left,
                    FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty TextWrappingProperty =
            DependencyProperty.Register("TextWrapping", typeof(TextWrapping), typeof(OutlinedTextBlock),
                new FrameworkPropertyMetadata(TextWrapping.NoWrap,
                    FrameworkPropertyMetadataOptions.AffectsRender |
                    FrameworkPropertyMetadataOptions.AffectsMeasure));

        public static readonly DependencyProperty FillProperty =
            DependencyProperty.Register("Fill", typeof(Brush), typeof(OutlinedTextBlock),
                new FrameworkPropertyMetadata(Brushes.White,
                    FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty StrokeProperty =
            DependencyProperty.Register("Stroke", typeof(Brush), typeof(OutlinedTextBlock),
                new FrameworkPropertyMetadata(Brushes.Black,
                    FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty StrokeThicknessProperty =
            DependencyProperty.Register("StrokeThickness", typeof(double), typeof(OutlinedTextBlock),
                new FrameworkPropertyMetadata(1.5,
                    FrameworkPropertyMetadataOptions.AffectsRender));

        // ── CLR Properties ─────────────────────────────────────────
        public string        Text            { get => (string)GetValue(TextProperty);           set => SetValue(TextProperty, value); }
        public double        FontSize        { get => (double)GetValue(FontSizeProperty);        set => SetValue(FontSizeProperty, value); }
        public FontWeight    FontWeight      { get => (FontWeight)GetValue(FontWeightProperty);  set => SetValue(FontWeightProperty, value); }
        public TextAlignment TextAlignment   { get => (TextAlignment)GetValue(TextAlignmentProperty); set => SetValue(TextAlignmentProperty, value); }
        public TextWrapping  TextWrapping    { get => (TextWrapping)GetValue(TextWrappingProperty);   set => SetValue(TextWrappingProperty, value); }
        public Brush         Fill           { get => (Brush)GetValue(FillProperty);             set => SetValue(FillProperty, value); }
        public Brush         Stroke         { get => (Brush)GetValue(StrokeProperty);           set => SetValue(StrokeProperty, value); }
        public double        StrokeThickness { get => (double)GetValue(StrokeThicknessProperty); set => SetValue(StrokeThicknessProperty, value); }

        /// <summary>코드-비하인드의 Foreground 접근을 Fill로 위임</summary>
        public Brush Foreground { get => Fill; set => Fill = value; }

        // ── Internal ───────────────────────────────────────────────
        private double _dpi = 1.0;

        protected override void OnRenderSizeChanged(SizeChangedInfo info)
        {
            base.OnRenderSizeChanged(info);
            InvalidateVisual();
        }

        private FormattedText BuildFormattedText(double maxWidth)
        {
            var typeface = new Typeface(
                new FontFamily("Segoe UI"),
                FontStyles.Normal,
                FontWeight,
                FontStretches.Normal);

            var ft = new FormattedText(
                Text ?? string.Empty,
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                typeface,
                FontSize,
                Fill,
                _dpi);

            ft.TextAlignment = TextAlignment;

            if (TextWrapping != TextWrapping.NoWrap &&
                !double.IsInfinity(maxWidth) && maxWidth > 0)
                ft.MaxTextWidth = maxWidth;

            return ft;
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            try { _dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip; }
            catch { _dpi = 1.0; }

            double pad  = StrokeThickness * 2;
            double maxW = TextWrapping != TextWrapping.NoWrap &&
                          !double.IsInfinity(availableSize.Width)
                          ? Math.Max(1, availableSize.Width - pad)
                          : double.PositiveInfinity;

            var ft = BuildFormattedText(maxW);
            return new Size(ft.Width + pad, ft.Height + pad);
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (string.IsNullOrEmpty(Text)) return;

            try { _dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip; }
            catch { _dpi = 1.0; }

            double pad  = StrokeThickness * 2;
            double maxW = TextWrapping != TextWrapping.NoWrap && ActualWidth > 0
                          ? Math.Max(1, ActualWidth - pad)
                          : double.PositiveInfinity;

            var ft  = BuildFormattedText(maxW);
            var geo = ft.BuildGeometry(new Point(StrokeThickness, StrokeThickness));

            // 1. 외곽선(Stroke) 먼저 그리기
            if (Stroke != null && StrokeThickness > 0)
            {
                var pen = new Pen(Stroke, pad) { LineJoin = PenLineJoin.Round };
                dc.DrawGeometry(null, pen, geo);
            }

            // 2. 텍스트 채우기(Fill) 위에 그리기
            dc.DrawGeometry(Fill, null, geo);
        }
    }
}
