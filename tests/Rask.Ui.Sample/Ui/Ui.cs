[assembly: RaskChainGroup(typeof(Parcels.Ui))]

namespace Parcels;

// Written once, with the first part taken out: Ui.Card is this app's where it has a UiCard, and the package's otherwise.
public abstract partial class Ui : Rask.Ui;
