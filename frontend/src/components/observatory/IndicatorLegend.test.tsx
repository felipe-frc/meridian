import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { snapshot } from "@/test/observatoryFixtures";
import { IndicatorLegend } from "./IndicatorLegend";
import { scaleValue } from "./observatoryFormat";

describe("interactive economic scale", () => {
  it("uses the real indicator intervals and restores on pointer exit or keyboard Escape", () => {
    const change = vi.fn();
    const { container, rerender } = render(<IndicatorLegend snapshot={snapshot} language="pt-BR" error={false} onBandChange={change} />);
    const bands = container.querySelectorAll<HTMLButtonElement>(".observatory-scale button");
    expect(bands).toHaveLength(6);
    expect(scaleValue(snapshot, 0)).toBeCloseTo(Number(snapshot.minValue));
    fireEvent.focus(bands[2]); expect(change).toHaveBeenLastCalledWith(2);
    rerender(<IndicatorLegend snapshot={snapshot} language="pt-BR" error={false} activeBand={2} onBandChange={change} />);
    expect(bands[2]).toHaveAttribute("aria-pressed", "true"); expect(bands[1]).toHaveAttribute("data-muted", "true");
    expect(bands[2]).not.toHaveAttribute("title");
    expect(screen.getByRole("status")).toHaveTextContent(/US\$\s*5,22\s*tri\s*–\s*US\$\s*8,09\s*tri/);
    fireEvent.keyDown(bands[2], { key: "Escape" }); expect(change).toHaveBeenLastCalledWith();
    fireEvent.pointerLeave(container.querySelector(".observatory-scale")!); expect(change).toHaveBeenLastCalledWith();
    expect(screen.getByText("Sem dados ≠ zero")).toBeInTheDocument();
  });
});
