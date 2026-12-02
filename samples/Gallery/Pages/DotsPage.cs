using Fuju;
using Fuju.Dots;
using static Fuju.UI;

namespace Gallery;

static class DotsPage
{
    public static Node Content() => Column(new Dots(), new Dots { Count = 5 }).Gap(12);
}
