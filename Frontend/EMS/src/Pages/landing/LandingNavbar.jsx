import React, { useEffect, useRef, useState } from "react";
import { Link, useLocation } from "react-router-dom";
import pirnavLogo from "../../assets/pirnav4.png";
import { useSuperAdminLogo } from "../../utils/brandingLogo";
import "./LandingPage.css";

const NAV_LINKS = [
  { label: "Home", hash: "#home" },
  { label: "Features", hash: "#features" },
  { label: "Pricing", hash: "#pricing" },
  { label: "Contact", hash: "#contact" },
  { label: "Request Demo", hash: "#request-demo" },
];

const DEFAULT_NAVBAR_HEIGHT = 55;

const LandingNavbar = ({ fixed = false }) => {
  const { logoSrc } = useSuperAdminLogo();
  const displayedLogo = logoSrc || pirnavLogo;
  const { pathname } = useLocation();
  const isHomePage = pathname === "/";
  const navbarRef = useRef(null);
  const [navbarHeight, setNavbarHeight] = useState(DEFAULT_NAVBAR_HEIGHT);

  useEffect(() => {
    if (!fixed) return undefined;
    const node = navbarRef.current;
    if (!node) return undefined;

    const updateHeight = () => {
      const nextHeight = Math.ceil(node.getBoundingClientRect().height);
      if (nextHeight > 0) {
        setNavbarHeight((prev) => (prev === nextHeight ? prev : nextHeight));
      }
    };

    const frameId = window.requestAnimationFrame(updateHeight);
    let observer;
    if (typeof ResizeObserver !== "undefined") {
      observer = new ResizeObserver(updateHeight);
      observer.observe(node);
    }
    window.addEventListener("resize", updateHeight);

    return () => {
      window.cancelAnimationFrame(frameId);
      observer?.disconnect();
      window.removeEventListener("resize", updateHeight);
    };
  }, [fixed]);

  return (
    <>
      <header
        ref={navbarRef}
        className={`landing-navbar${fixed ? " landing-navbar--fixed" : ""}`}
      >
        <div className="landing-shell landing-navbar-inner">
          <Link className="landing-brand" to="/">
            <div className="landing-brand-mark">
              {displayedLogo && <img src={displayedLogo} alt="Pirnav logo" />}
            </div>
          </Link>

          <nav className="landing-nav" aria-label="Primary">
            {NAV_LINKS.map((link) =>
              isHomePage ? (
                <a className="landing-nav-link" href={link.hash} key={link.label}>
                  {link.label}
                </a>
              ) : (
                <Link
                  className="landing-nav-link"
                  to={link.hash === "#home" ? "/" : `/${link.hash}`}
                  key={link.label}
                >
                  {link.label}
                </Link>
              )
            )}
          </nav>

          <div className="landing-nav-actions">
            <Link
              className="landing-secondary-action landing-nav-action"
              to="/login"
            >
              Login
            </Link>
            <Link
              className="landing-primary-action landing-nav-action"
              to="/register"
            >
              Get Started
            </Link>
          </div>
        </div>
      </header>
      {fixed && (
        <div
          className="landing-navbar-spacer"
          aria-hidden="true"
          style={{ height: `${navbarHeight}px` }}
        />
      )}
    </>
  );
};

export default LandingNavbar;
